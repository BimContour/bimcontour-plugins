using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.WallByFace.Core.Faces;
using BimContour.Revit.WallByFace.Core.Parameters;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Core.Targets;
using BimContour.Revit.WallByFace.Models;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     The build engine: it reads the geometry of the collected elements and creates the chosen target
///     category. For walls it keeps the previous face behavior — the soffit direction modes build a
///     temporary mass basis and turn the massing faces selected by the <see cref="FaceRule" /> into real
///     walls by face; the wall modes hand the elements to the <see cref="SideWallBuilder" />, which puts one
///     regular wall outside the chosen face of each element. The wall edge basis (<c>WallBasis.Edges</c>)
///     hands them to the <see cref="EdgeWallBuilder" />, which creates regular walls along the element
///     edges or the railing path. For «Выступающий профиль», «Желоб» и «Краевой выступ» it resolves the
///     document type of the category and hands the elements to the <see cref="HostedSweepBuilder" />, which
///     creates the hosted profiles along the element edges.
/// </summary>
/// <remarks>
///     The whole run is one transaction (<see cref="BuildRunTransaction" />) opened with
///     <see cref="WallByFaceFailureSuppressor" />, which deletes warnings and resolves errors instead of
///     cancelling the transaction: Revit receives the run as one undoable change, an element failure is
///     reported in its row, and only a refused commit rolls the whole run back. The mass basis is removed
///     inside the same transaction. The profile mode needs no wall type, no level and no mass basis, and it
///     never deletes the source elements: a hosted sweep lives on its host and dies with it.
/// </remarks>
public sealed class ElementBuildService
{
    private const double BoundsTolerance = 0.005;

    /// <summary>Feet per metre: the conversion of the perimeter step between metres and the internal unit.</summary>
    private const double FeetToMeters = 0.3048;

    /// <summary>The parameter the «Расчёт периметра» step fills when the source element had no value.</summary>
    private const string PerimeterParameterName = "Demo_Периметр";

    /// <summary>
    ///     A massing face whose normal is this vertical is flat: Revit refuses to create a face wall on a
    ///     horizontal face, so such a face is reported as skipped instead of raising an ArgumentException.
    /// </summary>
    private const double HorizontalNormalLimit = 0.99;

    /// <summary>
    ///     Tolerances of matching a freshly placed mass instance face to the face snapshot of the probe
    ///     instance: the area is compared in square metres, the normals by their dot product and the
    ///     centres in feet (0.01 ft ≈ 3 mm is the round trip noise through the family document).
    /// </summary>
    private const double MassFaceAreaTolerance = 0.001;

    private const double MassFaceNormalDotTolerance = 0.999;

    private const double MassFaceCenterTolerance = 0.01;

    private readonly MassBasisBuilder _massBasisBuilder;
    private readonly SideWallBuilder _sideBuilder;
    private readonly HostedSweepBuilder _hostedSweepBuilder;
    private readonly EdgeWallBuilder _edgeWallBuilder;
    private readonly WallSweepBuilder _wallSweepBuilder;
    private readonly ParameterTransferService _parameterTransfer;
    private readonly DocumentCatalogService _catalog;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<ElementBuildService> _logger;

    /// <summary>Creates the engine.</summary>
    /// <param name="massBasisBuilder">The temporary mass basis of the direction wall modes.</param>
    /// <param name="sideBuilder">The side-wall engine of the building-side and element-side wall modes.</param>
    /// <param name="hostedSweepBuilder">The hosted profile engine of the fascia, gutter and slab edge modes.</param>
    /// <param name="edgeWallBuilder">The edge-wall engine of the wall edge basis.</param>
    /// <param name="wallSweepBuilder">The wall-sweep engine of the «Выступающий профиль» target.</param>
    /// <param name="parameterTransfer">The parameter transfer of the created elements.</param>
    /// <param name="catalog">The document catalog the profile type is resolved through.</param>
    /// <param name="progress">The progress window shown by the wall modes.</param>
    /// <param name="logger">The plugin log.</param>
    public ElementBuildService(
        MassBasisBuilder massBasisBuilder,
        SideWallBuilder sideBuilder,
        HostedSweepBuilder hostedSweepBuilder,
        EdgeWallBuilder edgeWallBuilder,
        WallSweepBuilder wallSweepBuilder,
        ParameterTransferService parameterTransfer,
        DocumentCatalogService catalog,
        ProgressWindowService progress,
        ILogger<ElementBuildService> logger)
    {
        _massBasisBuilder = massBasisBuilder;
        _sideBuilder = sideBuilder;
        _hostedSweepBuilder = hostedSweepBuilder;
        _edgeWallBuilder = edgeWallBuilder;
        _wallSweepBuilder = wallSweepBuilder;
        _parameterTransfer = parameterTransfer;
        _catalog = catalog;
        _progress = progress;
        _logger = logger;
    }

    /// <summary>
    ///     Builds the target category for the given elements and returns one result row per element.
    ///     Must be called on the Revit thread (the view model posts it through <c>RevitTaskExecutor</c>).
    /// </summary>
    /// <param name="document">The document to build in.</param>
    /// <param name="elements">The elements the filter selected.</param>
    /// <param name="settings">
    ///     The run settings: the target category, the wall type and level, the face or edge rule, the
    ///     profile type and the source deletion of the wall modes.
    /// </param>
    /// <param name="ownerHandle">The Revit main window handle for the progress window.</param>
    public IReadOnlyList<BuildRow> Build(
        Document document,
        IReadOnlyList<Element> elements,
        AppSettings settings,
        IntPtr ownerHandle)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (elements is null) throw new ArgumentNullException(nameof(elements));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        // Revit dialogs are answered «ОК» for the whole run: a modal warning opened over the progress
        // window freezes the operation, and closing it with cancel rolls the pending transaction back.
        using var dialogSuppression = RevitContext.BeginDialogSuppressionScope(TaskDialogResult.Ok);

        var target = ParseTargetKind(settings.TargetKind);
        var isProfileTarget = TargetText.IsProfile(target);
        var createsWalls = TargetText.CreatesWalls(target);
        var isWallSweepTarget = target == TargetKind.Fascia;
        var isWallEdgeBasis = createsWalls && settings.WallBasis == (int)WallBasis.Edges;
        var usesEdges = (isProfileTarget && !isWallSweepTarget) || isWallEdgeBasis;
        var needsOnlyElement = usesEdges || isWallSweepTarget;

        var rows = new List<BuildRow>();
        var sources = new List<SourceElementInfo>();
        foreach (var element in elements)
        {
            var row = CreateRow(document, element);
            rows.Add(row);

            // The edge modes (the profile targets and the wall edge basis) do not build on the solid body
            // of the source: a roof or a floor is the host of the profile, a railing — whose geometry has
            // no solid body at all — gives its path, and the wall edge basis reads the element edges in
            // its engine. Reading the solids here would drop such an element as «Нет геометрии» before its
            // host or path is looked at.
            if (needsOnlyElement)
            {
                sources.Add(new SourceElementInfo(
                    element,
                    row.ElementId,
                    row.CategoryName,
                    row.Name,
                    row.FamilyName,
                    row.TypeName,
                    row.LevelName,
                    Array.Empty<Solid>(),
                    Array.Empty<BoundingBoxXYZ>()));
                continue;
            }

            IReadOnlyList<Solid> solids;
            IReadOnlyList<BoundingBoxXYZ> bounds;
            try
            {
                solids = SolidReader.ReadElementSolids(element);

                // The world bounds of the solids are read from their faces: GetBoundingBox() returns the
                // box in the element's own untransformed frame for family-instance geometry, so all
                // instances of one type would report the same box and the mass faces of the whole run
                // would be mapped to the first element.
                bounds = solids
                    .Select(SolidReader.ReadWorldBounds)
                    .Where(box => box is not null)
                    .Cast<BoundingBoxXYZ>()
                    .ToList();
            }
            catch (Exception exception)
            {
                // One element with unreadable geometry must not fail the whole run.
                _logger.LogWarning(exception, "WallByFace: не удалось прочитать геометрию элемента {ElementId}.", row.ElementId);
                row.Status = BuildStatus.Skipped;
                row.Message = "Геометрия элемента недоступна";
                continue;
            }

            if (solids.Count == 0 || bounds.Count != solids.Count)
            {
                row.Status = BuildStatus.Skipped;
                row.Message = "Нет геометрии";
                continue;
            }

            sources.Add(new SourceElementInfo(
                element,
                row.ElementId,
                row.CategoryName,
                row.Name,
                row.FamilyName,
                row.TypeName,
                row.LevelName,
                solids,
                bounds));
        }

        if (sources.Count == 0)
        {
            rows.ForEach(row => row.Status = BuildStatus.Skipped);
            return rows;
        }

        return BuildRun(document, sources, rows, target, settings, ownerHandle);
    }

    /// <summary>
    ///     Runs the build of one target inside the single transaction of the run: the transaction is
    ///     committed once at the end, so Revit receives the whole run as one undoable change and the model
    ///     cannot stay half-built. Element failures are caught inside the engines and reported per row;
    ///     only an exception of the run itself or a commit Revit refused rolls the whole run back.
    /// </summary>
    private IReadOnlyList<BuildRow> BuildRun(
        Document document,
        IReadOnlyList<SourceElementInfo> sources,
        IReadOnlyList<BuildRow> rows,
        TargetKind target,
        AppSettings settings,
        IntPtr ownerHandle)
    {
        var isProfile = TargetText.IsProfile(target);
        var createsWalls = TargetText.CreatesWalls(target);
        var isWallSweepTarget = target == TargetKind.Fascia;
        var isWallEdgeBasis = createsWalls && settings.WallBasis == (int)WallBasis.Edges;
        FaceRule? faceRule = null;
        WallType? wallType = null;
        Level? level = null;
        ElementType? profileType = null;

        if (createsWalls)
        {
            if (!isWallEdgeBasis) faceRule = CreateRule(settings);

            // The side modes (exterior/interior/front/back/left/right) create a regular wall with
            // Wall.Create, so they accept both basic and curtain wall types. The direction modes build
            // a wall on a mass face, which Revit accepts for basic types only (FaceWall), and the edge
            // basis duplicates the chosen type into a profile wall, so both need a basic type.
            wallType = ResolveWallType(document, settings.WallTypeId, faceRule);
            level = ResolveLevel(document, settings.LevelId);
            if (wallType is null || level is null)
            {
                foreach (var row in rows)
                {
                    if (row.Status == BuildStatus.Skipped) continue;
                    row.Status = BuildStatus.Error;
                    row.Message = wallType is null
                        ? (isWallEdgeBasis
                            ? "Нет типа стены для стен по кромкам"
                            : faceRule is { IsDirectionMode: true }
                                ? "Нет типа стены, допустимого для выбранной грани: для граней «Вниз»/«Вверх» Revit принимает только базовый тип стены (стена витража по грани массы не строится)"
                                : "Нет типа стены, допустимого для стены по грани")
                        : "Нет уровня для стен";
                }

                return rows;
            }
        }
        else if (isProfile)
        {
            var profileTypes = _catalog.ListProfileTypes(document, target);
            profileType = ResolveProfileType(document, target, profileTypes, settings.ProfileTypeIds);
            if (profileType is null)
            {
                SetError(rows, "Нет типа категории «" + TargetText.Name(target) + "»: создайте типоразмер в Revit");
                return rows;
            }
        }

        _progress.Show("Элементы по граням", ownerHandle);
        var result = rows;
        var failed = false;

        using (var run = BuildRunTransaction.Start(document, "Элементы по граням: " + TargetText.Name(target), _logger))
        {
            try
            {
                result = isWallSweepTarget
                    ? BuildWallSweeps(document, sources, rows, profileType!, settings)
                    : isProfile
                        ? BuildProfiles(document, sources, rows, target, profileType!, settings)
                        : isWallEdgeBasis
                            ? BuildWallEdges(document, sources, rows, wallType!, level!, settings)
                            : BuildWalls(document, sources, rows, faceRule!, wallType!, level!);

                // The parameters are read from the source elements and written to the created ones inside
                // the same transaction; the source elements are deleted only after the transfer. Every
                // created element receives the full value of the source parameter — «Demo_Периметр» included:
                // the perimeter is not divided between the profiles built from one element.
                ApplyParameterMappings(document, rows, settings);
                ComputeMissingPerimeters(document, rows, settings);
                if (target == TargetKind.Walls && settings.DeleteSourceElements) DeleteSources(document, rows);
            }
            catch (Exception exception)
            {
                failed = true;
                _logger.LogError(exception, "WallByFace: построение не удалось.");
                SetUnfinishedRowsError(rows, exception.Message);
            }

            var committed = !failed && run.Commit();
            if (!committed) MarkRunRolledBack(rows, run.Messages);
        }

        _progress.Close();
        return result;
    }

    /// <summary>
    ///     Builds regular walls along the selected element edges — the wall edge basis: a railing gives its
    ///     path, a roof or a floor the bottom contour or the whole horizontal contour, the wall type and the
    ///     level are the chosen ones, the height and the elevation come from the element.
    /// </summary>
    private IReadOnlyList<BuildRow> BuildWallEdges(
        Document document,
        IReadOnlyList<SourceElementInfo> sources,
        IReadOnlyList<BuildRow> rows,
        WallType wallType,
        Level level,
        AppSettings settings)
    {
        _edgeWallBuilder.Build(document, sources, rows, wallType, level, CreateEdgeRule(settings), settings.EdgeWallThicknessMm);
        return rows;
    }

    /// <summary>
    ///     Builds the «Выступающий профиль» wall sweeps: one sweep of the chosen «Выступающие профили»
    ///     type on the top of each selected wall. The host is always a wall, so a source element of another
    ///     category is reported as skipped by the engine.
    /// </summary>
    private IReadOnlyList<BuildRow> BuildWallSweeps(
        Document document,
        IReadOnlyList<SourceElementInfo> sources,
        IReadOnlyList<BuildRow> rows,
        ElementType sweepType,
        AppSettings settings)
    {
        _wallSweepBuilder.Build(document, sources, rows, sweepType, settings);
        return rows;
    }

    /// <summary>
    ///     Builds the walls of the run: the side modes create one regular wall outside the chosen face of
    ///     each element, the direction modes build the temporary mass basis and turn its faces into face
    ///     walls. The mass basis is removed inside the same transaction before the run is committed.
    /// </summary>
    private IReadOnlyList<BuildRow> BuildWalls(
        Document document,
        IReadOnlyList<SourceElementInfo> sources,
        IReadOnlyList<BuildRow> rows,
        FaceRule rule,
        WallType wallType,
        Level level)
    {
        // The wall modes (building side and element side) build regular walls outside the chosen faces
        // and need no mass basis.
        if (rule.IsWallMode)
        {
            _sideBuilder.Build(document, sources, rows, rule, wallType, level);
            return rows;
        }

        string? massPath = null;
        FamilyInstance? probeInstance = null;
        Family? massFamily = null;
        try
        {
            _progress.Report("Подготовка массы-основы…", 0, sources.Count);

            massPath = _massBasisBuilder.Create(document.Application, sources.SelectMany(source => source.Solids).ToList());
            DeleteStaleBasis(document, massPath);
            document.LoadFamily(massPath, out massFamily);
            probeInstance = PlaceMassBasis(document, massFamily, level);
            if (probeInstance is null)
            {
                foreach (var row in rows)
                {
                    if (row.Status == BuildStatus.Skipped) continue;
                    row.Status = BuildStatus.Error;
                    row.Message = "Масса-основа не создана";
                }

                return rows;
            }

            // The placed massing instance has no usable geometry until the document is regenerated; the
            // regeneration happens inside the run transaction, so no commit is needed for it.
            document.Regenerate();

            var processed = 0;
            foreach (var source in sources)
            {
                processed++;
                var row = rows.First(candidate => candidate.ElementId == source.ElementId);
                _progress.Report($"Элемент {processed} из {sources.Count}: {source.Name}", processed, sources.Count);

                var (faces, horizontalOnly) = ReadElementMassFaces(probeInstance, source, rule);
                if (faces.Count == 0)
                {
                    row.Status = BuildStatus.Skipped;
                    row.Message = horizontalOnly
                        ? "Грань горизонтальна: стена по грани Revit строится только по наклонной грани"
                        : "Грани не найдены на массе-основе";
                    continue;
                }

                BuildElementWalls(document, row, faces, rule, wallType, massFamily, level);
            }

            return rows;
        }
        finally
        {
            // The mass instances go away inside the run transaction: the walls created on their faces stay.
            DeleteMassInstance(document, probeInstance);
            DeleteMassBasis(document, null, massFamily);
            MassBasisBuilder.DeleteFile(massPath);
        }
    }

    /// <summary>
    ///     Copies the configured parameters of every source element into the elements the run created for
    ///     it. Runs inside the run transaction before the source elements are deleted, so the values are
    ///     read from a live source; a failed parameter is reported in the row but never discards the
    ///     created element.
    /// </summary>
    private void ApplyParameterMappings(Document document, IReadOnlyList<BuildRow> rows, AppSettings settings)
    {
        if (settings.ParameterMappings is null || settings.ParameterMappings.Count == 0) return;

        foreach (var row in rows)
        {
            if (!row.HasCreated) continue;
            if (!ElementIdCompat.TryCreate(row.ElementId, out var sourceId) || sourceId is null) continue;

            var source = document.GetElement(sourceId);
            if (source is null) continue;

            var report = _parameterTransfer.Transfer(document, source, row.CreatedIds, settings.ParameterMappings);
            if (!report.HasProblems) continue;

            var detail = "Параметры: скопировано "
                         + report.Copied.ToString(CultureInfo.InvariantCulture)
                         + ", пропущено "
                         + report.Missed.ToString(CultureInfo.InvariantCulture);
            if (report.FirstIssue is { Length: > 0 }) detail += " (" + report.FirstIssue + ")";
            row.Message = string.IsNullOrEmpty(row.Message) ? detail : row.Message + "; " + detail;
        }
    }

    /// <summary>
    ///     The «Расчёт периметра» step: a created element whose «Demo_Периметр» is still zero after the
    ///     parameter transfer (the source element had no perimeter to copy) gets the perimeter
    ///     <c>2·a + 2·b</c> — the length the engine measured for the created element and the width from the
    ///     step field. A created element with a transferred value keeps it.
    /// </summary>
    private void ComputeMissingPerimeters(Document document, IReadOnlyList<BuildRow> rows, AppSettings settings)
    {
        if (!settings.CalculatePerimeter || settings.PerimeterWidthMm <= 0) return;

        var widthMeters = settings.PerimeterWidthMm / 1000.0;
        foreach (var row in rows)
        {
            if (!row.HasCreated) continue;

            foreach (var createdId in row.CreatedIds)
            {
                if (!ElementIdCompat.TryCreate(createdId, out var elementId) || elementId is null) continue;
                var element = document.GetElement(elementId);
                if (element is null) continue;

                var parameter = FindWritableDoubleParameter(element, document, PerimeterParameterName);
                if (parameter is null || parameter.AsDouble() != 0) continue;

                var lengthMeters = CreatedElementLengthMeters(document, element);
                if (!PerimeterCalculator.TryCompute(lengthMeters, widthMeters, out var perimeterMeters)) continue;

                try
                {
                    parameter.Set(perimeterMeters / FeetToMeters);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException exception)
                {
                    _logger.LogWarning(exception, "WallByFace: не удалось записать расчётный {Parameter} созданному элементу {ElementId}.",
                        PerimeterParameterName, ElementIdCompat.ToLong(elementId));
                }
            }
        }
    }

    /// <summary>
    ///     The length the engine measured for the created element, in metres: the host wall length of a wall
    ///     sweep, the location curve of a created wall, or the largest bounding-box side for any other
    ///     created element (a hosted profile has no location curve).
    /// </summary>
    private static double CreatedElementLengthMeters(Document document, Element element)
    {
        switch (element)
        {
            case WallSweep sweep:
                var hostId = sweep.GetHostIds().FirstOrDefault();
                var host = hostId is null ? null : document.GetElement(hostId) as Wall;
                if (host?.Location is LocationCurve hostCurve) return hostCurve.Curve.Length * FeetToMeters;
                break;
            case Wall wall:
                if (wall.Location is LocationCurve wallCurve) return wallCurve.Curve.Length * FeetToMeters;
                break;
        }

        var bounds = element.get_BoundingBox(null);
        if (bounds is null) return 0;
        var dx = bounds.Max.X - bounds.Min.X;
        var dy = bounds.Max.Y - bounds.Min.Y;
        var dz = bounds.Max.Z - bounds.Min.Z;

        return Math.Max(dx, Math.Max(dy, dz)) * FeetToMeters;
    }

    /// <summary>Finds a writable double parameter on the element, then on its type.</summary>
    private static Parameter? FindWritableDoubleParameter(Element element, Document document, string name)
    {
        var parameter = element.LookupParameter(name);
        if (parameter is null)
        {
            var type = document.GetElement(element.GetTypeId());
            parameter = type?.LookupParameter(name);
        }

        if (parameter is null || parameter.IsReadOnly || parameter.StorageType != StorageType.Double) return null;

        return parameter;
    }
    /// <summary>
    ///     Marks the rows of a rolled back run as errors: the rows must not report elements the model does
    ///     not have after Revit refused the commit of the single run transaction.
    /// </summary>
    private static void MarkRunRolledBack(IReadOnlyList<BuildRow> rows, IReadOnlyList<string> messages)
    {
        var detail = messages.Count > 0 ? string.Join("; ", messages) : string.Empty;
        foreach (var row in rows)
        {
            if (row.Status != BuildStatus.Built) continue;

            row.Status = BuildStatus.Error;
            row.Message = detail.Length > 0
                ? "Прогон отменён Revit: " + detail
                : "Прогон отменён Revit";
            row.CreatedIds.Clear();
            row.AreaSquareMeters = 0;
            row.LengthMeters = 0;
        }
    }

    /// <summary>Marks the rows that were not finished when the run failed with the exception reason.</summary>
    private static void SetUnfinishedRowsError(IReadOnlyList<BuildRow> rows, string message)
    {
        foreach (var row in rows)
        {
            if (row.Status is BuildStatus.Built or BuildStatus.Skipped or BuildStatus.Error) continue;
            row.Status = BuildStatus.Error;
            row.Message = message;
        }
    }
    /// <summary>
    ///     Builds the result rows of a scan without touching the model: the elements are reported as
    ///     found, with the metadata the results table shows.
    /// </summary>
    /// <param name="document">The document the elements belong to.</param>
    /// <param name="elements">The elements the filter selected.</param>
    public IReadOnlyList<BuildRow> Preview(Document document, IReadOnlyList<Element> elements)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (elements is null) throw new ArgumentNullException(nameof(elements));

        return elements.Select(element => CreateRow(document, element)).ToList();
    }

    /// <summary>
    ///     Builds the hosted profiles of the profile target: resolves the type of the profile category
    ///     and hands the elements to the <see cref="HostedSweepBuilder" />. A document without a type of
    ///     the category gets the whole table reported as an error: Revit cannot create a hosted sweep
    ///     without a type.
    /// </summary>
    private IReadOnlyList<BuildRow> BuildProfiles(
        Document document,
        IReadOnlyList<SourceElementInfo> sources,
        IReadOnlyList<BuildRow> rows,
        TargetKind target,
        ElementType profileType,
        AppSettings settings)
    {
        return _hostedSweepBuilder.Build(
            document,
            sources,
            rows,
            target,
            profileType,
            CreateEdgeRule(settings));
    }

    /// <summary>
    ///     Resolves the document type of the profile category: the type the user chose for the category,
    ///     or the first type of the category when the stored one is gone. The type class is checked as
    ///     well, so a stale id of another category cannot be cast to the wrong sweep type.
    /// </summary>
    private static ElementType? ResolveProfileType(
        Document document,
        TargetKind target,
        IReadOnlyList<ElementTypeOption> profileTypes,
        IReadOnlyDictionary<int, long> profileTypeIds)
    {
        if (profileTypes.Count == 0) return null;

        var preferredId = profileTypeIds.TryGetValue((int)target, out var storedId) ? storedId : 0;
        var chosen = profileTypes.FirstOrDefault(option => option.Id == preferredId) ?? profileTypes[0];
        if (!ElementIdCompat.TryCreate(chosen.Id, out var elementId) || elementId is null) return null;

        var element = document.GetElement(elementId);
        return target switch
        {
            TargetKind.Fascia => element is ElementType sweepType
                                 && element.Category is not null
                                 && ElementIdCompat.ToLong(element.Category.Id) == (int)BuiltInCategory.OST_Cornices
                ? sweepType
                : null,
            TargetKind.Gutter => element as GutterType,
            TargetKind.SlabEdge => element as SlabEdgeType,
            _ => null
        };
    }

    private static FaceRule CreateRule(AppSettings settings)
    {
        var mode = settings.FaceMode switch
        {
            (int)FaceMode.Up => FaceMode.Up,
            (int)FaceMode.Exterior => FaceMode.Exterior,
            (int)FaceMode.Interior => FaceMode.Interior,
            (int)FaceMode.Front => FaceMode.Front,
            (int)FaceMode.Back => FaceMode.Back,
            (int)FaceMode.Left => FaceMode.Left,
            (int)FaceMode.Right => FaceMode.Right,
            _ => FaceMode.Down
        };

        return new FaceRule(mode, settings.MaxAngleDegrees, settings.MinAreaSquareMeters);
    }

    private static EdgeRule CreateEdgeRule(AppSettings settings)
    {
        var mode = settings.EdgeMode switch
        {
            (int)EdgeMode.Contour => EdgeMode.Contour,
            _ => EdgeMode.Bottom
        };

        return new EdgeRule(mode, WallByFaceConstants.ProfileMinimumLengthMeters, WallByFaceConstants.EdgeToleranceMeters);
    }

    private static TargetKind ParseTargetKind(int value) => value switch
    {
        (int)TargetKind.Fascia => TargetKind.Fascia,
        (int)TargetKind.Gutter => TargetKind.Gutter,
        (int)TargetKind.SlabEdge => TargetKind.SlabEdge,
        _ => TargetKind.Walls
    };

    /// <summary>
    ///     Marks every row of the table as an error with the given message: an error of the whole run —
    ///     a missing profile type, for instance — concerns every source element, the skipped ones
    ///     included.
    /// </summary>
    private static void SetError(IReadOnlyList<BuildRow> rows, string message)
    {
        foreach (var row in rows)
        {
            row.Status = BuildStatus.Error;
            row.Message = message;
        }
    }

    private void BuildElementWalls(
        Document document,
        BuildRow row,
        IReadOnlyList<MassFaceSnapshot> faces,
        FaceRule rule,
        WallType wallType,
        Family? massFamily,
        Level level)
    {
        var wallIds = new List<long>();
        var area = 0.0;
        string? firstError = null;

        foreach (var face in faces)
        {
            if (!FaceSelector.IsSelected(face.Candidate, rule)) continue;

            // Every face wall goes on its own temporary mass instance. Walls hosted by one mass are
            // stitched to each other on the commit, and when that miter fails Revit trims the wall end —
            // the run then leaves the wall short of the neighbouring panel. Separate hosts keep every
            // wall exactly on its own face.
            var host = PlaceMassBasis(document, massFamily, level);
            if (host is null) continue;

            try
            {
                document.Regenerate();
                var massFace = MatchMassFace(host, face);
                if (massFace is null) continue;

                var wall = CreateFaceWall(document, wallType, massFace.Reference);
                if (wall is null) continue;

                wallIds.Add(ElementIdCompat.ToLong(wall.Id));
                area += face.Candidate.AreaSquareMeters;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException exception)
            {
                firstError ??= exception.Message;
                _logger.LogWarning(exception, "WallByFace: грань не стала стеной.");
            }
            finally
            {
                DeleteMassInstance(document, host);
            }
        }

        row.CreatedIds.AddRange(wallIds);
        row.AreaSquareMeters = Math.Round(area, 4);

        if (wallIds.Count > 0)
        {
            row.Status = BuildStatus.Built;
            return;
        }

        row.Status = BuildStatus.Skipped;
        row.Message = firstError is { Length: > 0 }
            ? firstError
            : "Нет граней, подходящих под правило";
    }

    /// <summary>
    ///     Reads the massing faces of one source element from the probe mass instance and snapshots them
    ///     into plain data. The mass geometry is re-read per element on purpose: a Face is invalidated by
    ///     the document regeneration of the previous element's walls. A horizontal face is dropped as
    ///     well: Revit creates a face wall only on a vertical or sloped face, a flat soffit face cannot
    ///     become one.
    /// </summary>
    /// <returns>
    ///     The wall-like sloped faces and whether every selected face was horizontal (so the row can tell
    ///     that apart from "no face fits the rule").
    /// </returns>
    private static (List<MassFaceSnapshot> Faces, bool HorizontalOnly) ReadElementMassFaces(
        FamilyInstance massInstance,
        SourceElementInfo source,
        FaceRule rule)
    {
        var options = new Options { DetailLevel = ViewDetailLevel.Fine, ComputeReferences = true };
        var massSolids = SolidReader.ReadSolids(massInstance.get_Geometry(options));
        var facesByElement = SolidReader.MapMassFacesToElements(massSolids, new[] { source }, BoundsTolerance);
        if (!facesByElement.TryGetValue(source.ElementId, out var faces))
            return (new List<MassFaceSnapshot>(), false);

        var selected = faces
            .Select(SnapshotFace)
            .Where(face => FaceSelector.IsSelected(face.Candidate, rule))
            .ToList();

        var sloped = selected
            .Where(face => Math.Abs(face.Candidate.NormalZ) < HorizontalNormalLimit)
            .ToList();

        return (sloped, selected.Count > 0);
    }

    private static FaceWall? CreateFaceWall(Document document, WallType wallType, Reference reference)
    {
        try
        {
            return FaceWall.Create(document, wallType.Id, WallLocationLine.FinishFaceExterior, reference);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // Some faces have no usable exterior finish reference; the wall centreline still works.
            return FaceWall.Create(document, wallType.Id, WallLocationLine.CoreCenterline, reference);
        }
    }

    /// <summary>
    ///     Snapshots a massing face into the plain data the rule reads plus the face centre, so a fresh
    ///     mass instance placed later can be matched back to this face. The <see cref="Face" /> itself
    ///     is dropped: it is valid only until the next document regeneration.
    /// </summary>
    private static MassFaceSnapshot SnapshotFace(Face face)
    {
        var bounds = face.GetBoundingBox();
        var center = new UV((bounds.Min.U + bounds.Max.U) / 2.0, (bounds.Min.V + bounds.Max.V) / 2.0);
        var normal = face.ComputeNormal(center);
        XYZ? point = null;
        try
        {
            point = face.Evaluate(center);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // A face without an evaluable interior is still usable by area and normal.
        }

        var candidate = new FaceCandidate(
            face.Area * 0.09290304,
            normal.X,
            normal.Y,
            normal.Z);

        return new MassFaceSnapshot(candidate, point);
    }

    /// <summary>
    ///     Finds the face of the freshly placed mass instance that repeats the snapshot: the same area,
    ///     the same normal and the same centre. The instance is a copy of the source solids, so the match
    ///     is exact up to the round trip through the family document.
    /// </summary>
    private static Face? MatchMassFace(FamilyInstance massInstance, MassFaceSnapshot snapshot)
    {
        var options = new Options { DetailLevel = ViewDetailLevel.Fine, ComputeReferences = true };
        var solids = SolidReader.ReadSolids(massInstance.get_Geometry(options));
        foreach (var solid in solids)
        {
            foreach (Face face in solid.Faces)
            {
                var area = face.Area * 0.09290304;
                if (Math.Abs(area - snapshot.Candidate.AreaSquareMeters) > MassFaceAreaTolerance) continue;

                var bounds = face.GetBoundingBox();
                var center = new UV((bounds.Min.U + bounds.Max.U) / 2.0, (bounds.Min.V + bounds.Max.V) / 2.0);
                var normal = face.ComputeNormal(center);
                var dot = normal.X * snapshot.Candidate.NormalX
                          + normal.Y * snapshot.Candidate.NormalY
                          + normal.Z * snapshot.Candidate.NormalZ;
                if (dot < MassFaceNormalDotTolerance) continue;

                if (snapshot.Center is not null)
                {
                    XYZ point;
                    try
                    {
                        point = face.Evaluate(center);
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException)
                    {
                        continue;
                    }

                    if (point.DistanceTo(snapshot.Center) > MassFaceCenterTolerance) continue;
                }

                return face;
            }
        }

        return null;
    }

    /// <summary>Deletes one temporary mass instance; a missing or already deleted one is ignored.</summary>
    private static void DeleteMassInstance(Document document, FamilyInstance? instance)
    {
        if (instance is null) return;
        try
        {
            document.Delete(instance.Id);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
        }
    }

    /// <summary>One massing face the wall is built from: the plain rule data and the face centre.</summary>
    private sealed class MassFaceSnapshot
    {
        public MassFaceSnapshot(FaceCandidate candidate, XYZ? center)
        {
            Candidate = candidate;
            Center = center;
        }

        public FaceCandidate Candidate { get; }

        public XYZ? Center { get; }
    }

    private static FamilyInstance? PlaceMassBasis(Document document, Family? family, Level level)
    {
        if (family is null) return null;

        FamilySymbol? symbol = null;
        foreach (var symbolId in family.GetFamilySymbolIds())
        {
            symbol = symbolId.ToElement<FamilySymbol>(document);
            if (symbol is not null) break;
        }

        if (symbol is null) return null;
        if (!symbol.IsActive) symbol.Activate();

        // The mass family geometry is copied from the source solids in world coordinates. A level-based
        // instance placed at Z = 0 sits at the level's project elevation, so the point is lowered by it
        // to keep the mass faces exactly on the source geometry; Level.Elevation is relative to the
        // project base point and would shift the mass when the base point is displaced.
        return document.Create.NewFamilyInstance(
            new XYZ(0, 0, -level.ProjectElevation),
            symbol,
            level,
            Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
    }

    /// <summary>
    ///     Removes a basis family left by an interrupted previous run: a loadable family whose name
    ///     matches <paramref name="massPath" /> would make <c>LoadFamily</c> fail.
    /// </summary>
    private static void DeleteStaleBasis(Document document, string massPath)
    {
        var familyName = System.IO.Path.GetFileNameWithoutExtension(massPath);
        var instanceIds = new List<ElementId>();
        var familyIds = new List<ElementId>();

        foreach (var instance in document.CollectElements().OfClass<FamilyInstance>().ToElements().Cast<FamilyInstance>())
        {
            var symbolFamily = instance.Symbol?.Family;
            if (symbolFamily is not null && string.Equals(symbolFamily.Name, familyName, StringComparison.OrdinalIgnoreCase))
                instanceIds.Add(instance.Id);
        }

        foreach (var family in document.CollectElements().OfClass<Family>().ToElements().Cast<Family>())
        {
            if (string.Equals(family.Name, familyName, StringComparison.OrdinalIgnoreCase)) familyIds.Add(family.Id);
        }

        foreach (var id in instanceIds)
        {
            try { document.Delete(id); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
        }

        foreach (var id in familyIds)
        {
            try { document.Delete(id); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
        }
    }

    /// <summary>
    ///     Deletes the temporary mass basis inside the open run transaction. Best-effort: a basis Revit
    ///     refuses to delete is left to the user and the run is not failed over it.
    /// </summary>
    private static void DeleteMassBasis(Document document, FamilyInstance? massInstance, Family? massFamily)
    {
        if (massInstance is null && massFamily is null) return;

        if (massInstance is not null)
        {
            try { document.Delete(massInstance.Id); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
        }

        if (massFamily is not null)
        {
            try { document.Delete(massFamily.Id); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
        }
    }

    /// <summary>
    ///     Deletes the source elements of the built rows inside the open run transaction.
    /// </summary>
    internal static void DeleteSources(Document document, IReadOnlyList<BuildRow> rows)
    {
        var ids = rows
            .Where(row => row.HasCreated)
            .Select(row => ElementIdCompat.TryCreate(row.ElementId, out var id) ? id : null)
            .Where(id => id is not null)
            .Cast<ElementId>()
            .ToList();

        foreach (var id in ids)
        {
            try { document.Delete(id); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
        }
    }

    /// <summary>
    ///     Resolves the wall type of the run: the chosen type when the current basis and face mode accept
    ///     it, otherwise the first acceptable type. A curtain wall is accepted only by the side modes — the
    ///     direction modes build a face wall that Revit accepts for basic types only, and the edge basis
    ///     duplicates the type into a profile wall. A chosen curtain wall type the mode rejects returns
    ///     null instead of being replaced with a basic wall type of another name.
    /// </summary>
    private static WallType? ResolveWallType(Document document, long preferredId, FaceRule? faceRule)
    {
        if (ElementIdCompat.TryCreate(preferredId, out var preferredElementId)
            && document.GetElement(preferredElementId) is WallType preferred)
        {
            if (IsWallTypeAllowed(document, preferred, faceRule)) return preferred;
            if (preferred.Kind == WallKind.Curtain) return null;
        }

        foreach (var wallType in document.CollectElements().OfClass<WallType>().ToElements().Cast<WallType>())
        {
            if (!IsWallTypeAllowed(document, wallType, faceRule)) continue;
            return wallType;
        }

        return null;
    }

    private static bool IsWallTypeAllowed(Document document, WallType wallType, FaceRule? faceRule)
    {
        if (wallType.Kind == WallKind.Curtain) return faceRule is { IsWallMode: true };
        if (wallType.Kind != WallKind.Basic) return false;

        return faceRule is null || faceRule.IsWallMode || FaceWall.IsWallTypeValidForFaceWall(document, wallType.Id);
    }

    private static Level? ResolveLevel(Document document, long preferredId)
    {
        if (ElementIdCompat.TryCreate(preferredId, out var preferredElementId)
            && document.GetElement(preferredElementId) is Level preferred)
        {
            return preferred;
        }

        return document.CollectElements().OfClass<Level>().ToElements().Cast<Level>()
            .OrderBy(level => level.Elevation)
            .FirstOrDefault();
    }

    private static BuildRow CreateRow(Document document, Element element)
    {
        var categoryName = element.Category?.Name ?? string.Empty;
        var familyName = string.Empty;
        if (element is FamilyInstance instance && instance.Symbol?.Family is { } family) familyName = family.Name;

        var typeName = string.Empty;
        var typeId = element.GetTypeId();
        if (typeId is not null && typeId != ElementId.InvalidElementId)
            typeName = typeId.ToElement<Element>(document)?.Name ?? string.Empty;

        var levelName = string.Empty;
        if (document.GetElement(element.LevelId) is Level level) levelName = level.Name;

        return new BuildRow(
            ElementIdCompat.ToLong(element.Id),
            categoryName,
            element.Name,
            familyName,
            typeName,
            levelName);
    }
}
