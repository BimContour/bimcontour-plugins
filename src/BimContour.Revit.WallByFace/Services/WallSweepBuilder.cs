using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Core.Targets;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     The wall-sweep engine of the «Выступающий профиль» target. It creates `WallSweep` elements of the
///     chosen «Выступающие профили» type in two ways:
///     <list type="bullet">
///         <item>on a selected wall — one sweep along the top edge of that wall;</item>
///         <item>
///             on a selected roof or railing — one sweep per bottom-contour / path segment. A wall sweep
///             can only live on a wall, so for every segment a dedicated thin host wall is built along
///             the segment and the sweep is created on its top; the profile follows the segment exactly
///             and the total profile length equals the contour/path length.
///         </item>
///     </list>
/// </summary>
/// <remarks>
///     Revit creates a wall sweep with <c>WallSweep.Create(Wall, ElementId, WallSweepInfo)</c>: the host is
///     always a wall. The sweep sits at the host top, so <see cref="WallSweepInfo.Distance" /> is measured
///     from the base plane of the wall — the level of a level-based wall, not the wall base offset by the
///     level: the distance to the top is the top elevation minus the base plane elevation. For a
///     roof/railing segment the host wall is placed so that its top
///     lies on the segment curve: the base is the section height below the curve, and the
///     wall offset is computed from the level. The host walls are of the dedicated
///     <see cref="HostWallTypeName" /> type, so they can be hidden with a view filter; a repeated run reuses
///     an existing host wall and skips a segment that already carries a sweep of the chosen type.
/// </remarks>
public sealed class WallSweepBuilder
{
    private const double FeetToMeters = 0.3048;

    /// <summary>The edge tolerance in feet (2 mm), the same as the profile edge rule.</summary>
    private const double ToleranceFeet = 0.002 / FeetToMeters;

    /// <summary>The smallest host wall height, in feet — the Revit minimum for a wall.</summary>
    private const double MinimumHostWallHeightFeet = 33.0 / 304.8;

    /// <summary>The name prefix of the dedicated host wall types the host walls are built with.</summary>
    public const string HostWallTypeName = "BimContour — основа выступающего профиля";

    /// <summary>The value of the «Код по классификатору» type parameter of every host wall type.</summary>
    private const string HostWallClassifier = "999";

    private readonly ProgressWindowService _progress;
    private readonly ILogger<WallSweepBuilder> _logger;

    /// <summary>Creates the engine.</summary>
    /// <param name="progress">The progress window shown while the profiles are created.</param>
    /// <param name="logger">The plugin log.</param>
    public WallSweepBuilder(ProgressWindowService progress, ILogger<WallSweepBuilder> logger)
    {
        _progress = progress;
        _logger = logger;
    }

    /// <summary>
    ///     Creates the wall sweeps of the collected elements and returns the result rows. Must be called on
    ///     the Revit thread inside the run transaction.
    /// </summary>
    /// <param name="document">The document to build in.</param>
    /// <param name="sources">The collected elements: walls, roofs and railings are accepted.</param>
    /// <param name="rows">The result rows, one per collected element, in the filter order.</param>
    /// <param name="sweepType">The «Выступающие профили» type of the sweep.</param>
    /// <param name="settings">The run settings, read for the fallback host level and the base wall type.</param>
    internal IReadOnlyList<BuildRow> Build(
        Document document,
        IReadOnlyList<SourceElementInfo> sources,
        IReadOnlyList<BuildRow> rows,
        ElementType sweepType,
        AppSettings settings)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (rows is null) throw new ArgumentNullException(nameof(rows));
        if (sweepType is null) throw new ArgumentNullException(nameof(sweepType));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var hostTypes = new Dictionary<int, WallType>();
        var profileTypes = new Dictionary<string, ElementType>(StringComparer.Ordinal);
        var processed = 0;
        foreach (var source in sources)
        {
            processed++;
            _progress.Report(
                "Элемент " + processed + " из " + sources.Count + ": " + source.Name,
                processed,
                sources.Count);

            var row = rows.FirstOrDefault(candidate => candidate.ElementId == source.ElementId);
            if (row is null || row.Status == BuildStatus.Skipped) continue;

            try
            {
                BuildElement(document, source, row, sweepType, settings, hostTypes, profileTypes);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "WallByFace: выступающий профиль элемента {ElementId} не создан.", source.ElementId);
                row.Status = BuildStatus.Error;
                row.Message = exception.Message;
            }
        }

        return rows;
    }

    /// <summary>Routes one element to the wall-top or the contour-segment mode.</summary>
    private void BuildElement(
        Document document,
        SourceElementInfo source,
        BuildRow row,
        ElementType sweepType,
        AppSettings settings,
        IDictionary<int, WallType> hostTypes,
        IDictionary<string, ElementType> profileTypes)
    {
        // The profile type of the source element is resolved only when a profile is created or an existing
        // profile is renamed: a row where every edge is already occupied must not leave an unused type.
        Func<ElementType> elementType = () => ResolveProfileType(document, sweepType, source, profileTypes);
        switch (source.Element)
        {
            case Wall wall:
                BuildOnWall(document, wall, row, sweepType, elementType);
                return;
            case RoofBase roof:
                BuildOnContour(document, roof, row, sweepType, elementType, settings, hostTypes);
                return;
            case Railing railing:
                BuildOnContour(document, railing, row, sweepType, elementType, settings, hostTypes);
                return;
            default:
                var category = string.IsNullOrWhiteSpace(row.CategoryName) ? "не стена" : "«" + row.CategoryName + "»";
                row.Status = BuildStatus.Skipped;
                row.Message = "«Выступающий профиль» создаётся на стенах, по нижним кромкам крыш и по трассе "
                              + "ограждений: категория "
                              + category
                              + " не подходит.";
                return;
        }
    }

    /// <summary>Creates one sweep along the top of a selected wall.</summary>
    private void BuildOnWall(
        Document document,
        Wall wall,
        BuildRow row,
        ElementType baseSweepType,
        Func<ElementType> elementType)
    {
        if (ReuseExistingSweeps(document, wall, baseSweepType, elementType, isHelperHost: false))
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "На стене уже есть выступающий профиль этого типа";
            return;
        }

        var heightFeet = ReadWallHeight(wall);
        if (heightFeet <= 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "Не удалось определить высоту стены";
            return;
        }

        try
        {
            var sweep = CreateSweep(wall, elementType(), SweepDistanceFeet(wall));
            if (sweep is null)
            {
                row.Status = BuildStatus.Skipped;
                row.Message = "Профиль не создан";
                return;
            }

            ProfileHostMarks.Mark(sweep, new[] { WallSignature(wall) });
            row.CreatedIds.Add(ElementIdCompat.ToLong(sweep.Id));
            if (wall.Location is LocationCurve location)
            {
                row.LengthMeters = Math.Round(location.Curve.Length * FeetToMeters, 4);
            }

            row.Status = BuildStatus.Built;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException exception)
        {
            row.Status = BuildStatus.Error;
            row.Message = Describe(exception);
            _logger.LogWarning(exception, "WallByFace: стена {ElementId} не приняла выступающий профиль.", row.ElementId);
        }
    }

    /// <summary>
    ///     Creates the host wall and the sweep of every bottom-contour / path segment of a roof or railing.
    ///     The host walls are created first and the document is regenerated once, because Revit refuses to
    ///     host a wall sweep on a wall that has not been regenerated yet.
    /// </summary>
    private void BuildOnContour(
        Document document,
        Element element,
        BuildRow row,
        ElementType baseSweepType,
        Func<ElementType> elementType,
        AppSettings settings,
        IDictionary<int, WallType> hostTypes)
    {
        var segments = element is RoofBase
            ? ReadRoofSegments(element, ParseEdgeMode(settings.EdgeMode))
            : ReadRailingSegments(element);
        if (segments.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "Нет горизонтальных нижних кромок для выступающего профиля";
            return;
        }

        var level = ResolveLevel(document, element, settings);
        if (level is null)
        {
            row.Status = BuildStatus.Error;
            row.Message = "Нет уровня для основы выступающего профиля";
            return;
        }

        var section = ReadSection(document, element, settings);
        WallType hostType;
        try
        {
            hostType = ResolveHostWallType(document, settings, section.ThicknessMm, hostTypes);
        }
        catch (Exception exception)
        {
            row.Status = BuildStatus.Error;
            row.Message = "Не удалось создать тип стены-основы: " + exception.Message;
            _logger.LogError(exception, "WallByFace: не удалось создать тип стены-основы профиля.");
            return;
        }

        var hostWalls = new FilteredElementCollector(document)
            .OfClass(typeof(Wall))
            .Cast<Wall>()
            .Where(wall => ElementIdCompat.ToLong(wall.GetTypeId()) == ElementIdCompat.ToLong(hostType.Id))
            .ToList();

        var planned = new List<PlannedSweep>(segments.Count);
        var createdHosts = new List<Wall>();
        var errors = new List<string>();
        var alreadyCovered = 0;

        foreach (var segment in segments)
        {
            var host = FindHostWall(hostWalls, segment)
                       ?? hostWalls.FirstOrDefault(wall => ProfileHostMarks.HasSignature(wall, segment.Signature));
            if (host is not null)
            {
                ProfileHostMarks.Mark(host, new[] { segment.Signature });
                if (ReuseExistingSweeps(document, host, baseSweepType, elementType, isHelperHost: true))
                {
                    alreadyCovered++;
                    continue;
                }

                planned.Add(new PlannedSweep(host, segment));
                continue;
            }

            try
            {
                var wall = CreateHostWall(document, hostType, level, segment, section);
                if (wall is null)
                {
                    errors.Add("сегмент не стал стеной-основой");
                    continue;
                }

                createdHosts.Add(wall);
                hostWalls.Add(wall);
                ProfileHostMarks.Mark(wall, new[] { segment.Signature });
                planned.Add(new PlannedSweep(wall, segment));
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException exception)
            {
                errors.Add(Describe(exception));
                _logger.LogWarning(exception, "WallByFace: сегмент {Length} элемента {ElementId} не стал стеной-основой.",
                    segment.LengthFeet, row.ElementId);
            }
        }

        if (planned.Count == 0)
        {
            row.Status = errors.Count > 0 ? BuildStatus.Error : BuildStatus.Skipped;
            row.Message = errors.Count > 0
                ? "Кромки не стали профилями: " + errors[0]
                : alreadyCovered > 0
                    ? "Все подходящие кромки уже заняты профилями (" + alreadyCovered + ")"
                    : "Кромки не стали профилями";
            return;
        }

        if (createdHosts.Count > 0)
        {
            // A wall sweep cannot be hosted by a wall from the same transaction without regeneration.
            document.Regenerate();
        }

        var createdProfiles = 0;
        var lengthMeters = 0.0;
        foreach (var plannedSweep in planned)
        {
            try
            {
                var sweep = CreateSweep(plannedSweep.Host, elementType(), SweepDistanceFeet(plannedSweep.Host));
                if (sweep is null)
                {
                    errors.Add("профиль не создан");
                    continue;
                }

                ProfileHostMarks.Mark(sweep, new[] { plannedSweep.Segment.Signature });
                row.CreatedIds.Add(ElementIdCompat.ToLong(sweep.Id));
                createdProfiles++;
                lengthMeters += plannedSweep.Segment.LengthFeet * FeetToMeters;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException exception)
            {
                errors.Add(Describe(exception));
                _logger.LogWarning(exception, "WallByFace: стена-основа {HostId} элемента {ElementId} не приняла профиль.",
                    ElementIdCompat.ToLong(plannedSweep.Host.Id), row.ElementId);
            }
        }

        if (createdProfiles == 0)
        {
            DeleteUnusedHosts(document, createdHosts);
            row.Status = BuildStatus.Error;
            row.Message = errors.Count > 0
                ? "Кромки не стали профилями: " + errors[0]
                : "Кромки не стали профилями";
            return;
        }

        row.Status = BuildStatus.Built;
        row.LengthMeters = Math.Round(lengthMeters, 4);
        var message = new List<string>
        {
            "Профилей: " + createdProfiles,
            "стен-основ: " + planned.Count,
            "сечение основы: " + Math.Round(section.ThicknessMm) + "×" + Math.Round(section.HeightFeet * 304.8) + " мм"
        };
        if (alreadyCovered > 0) message.Add("уже занято: " + alreadyCovered);
        if (errors.Count > 0) message.Add("пропущено сегментов: " + errors.Count + " (" + errors[0] + ")");
        row.Message = string.Join("; ", message);
    }

    /// <summary>
    ///     Reads the horizontal edges of a roof as wall-sweep segments: the bottom contour in the «Нижние»
    ///     mode, one edge per plan contour line in the «Весь контур» mode. Sloped and vertical edges cannot
    ///     be wall-sweep paths and are not returned.
    /// </summary>
    private static List<HostSegment> ReadRoofSegments(Element element, EdgeMode mode)
    {
        var curves = new List<Curve>();
        var planLines = new List<string>();
        var elevations = new List<double>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var bounds = element.get_BoundingBox(null);
        if (bounds is null) return new List<HostSegment>();

        var minimumZ = bounds.Min.Z;
        foreach (var solid in SolidReader.ReadElementSolids(element))
        {
            foreach (Edge edge in solid.Edges)
            {
                Curve? curve;
                try
                {
                    curve = edge.AsCurve();
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException)
                {
                    continue;
                }

                if (curve is null || curve is not (Line or Arc)) continue;
                if (!IsHorizontal(curve)) continue;

                var start = curve.GetEndPoint(0);
                var end = curve.GetEndPoint(1);
                if (mode == EdgeMode.Bottom
                    && (Math.Abs(start.Z - minimumZ) > ToleranceFeet || Math.Abs(end.Z - minimumZ) > ToleranceFeet))
                {
                    continue;
                }

                var signature = EdgeReader.SignatureOf(start, end);
                if (!seen.Add(signature)) continue;
                curves.Add(curve);
                planLines.Add(PlanLineKeyOf(curve));
                elevations.Add(Math.Min(start.Z, end.Z));
            }
        }

        if (mode == EdgeMode.Bottom) return curves.SelectMany(SplitSegments).ToList();

        return PlanContourSelector
            .SelectLowestPerPlanLine(planLines, elevations)
            .SelectMany(index => SplitSegments(curves[index]))
            .ToList();
    }

    /// <summary>
    ///     The plan signature of a contour edge: the projected endpoints, or the centre and the radius of a
    ///     closed circle — the top and the bottom circles of a round roof share the line in plan, but their
    ///     read arcs may start at different points and go in different directions.
    /// </summary>
    private static string PlanLineKeyOf(Curve curve)
    {
        var start = curve.GetEndPoint(0);
        var end = curve.GetEndPoint(1);
        if (curve is Arc arc && start.DistanceTo(end) <= ToleranceFeet)
        {
            return PlanContourSelector.CirclePlanLineKey(
                arc.Center.X * FeetToMeters,
                arc.Center.Y * FeetToMeters,
                arc.Radius * FeetToMeters);
        }

        return PlanContourSelector.PlanLineKey(
            start.X * FeetToMeters,
            start.Y * FeetToMeters,
            end.X * FeetToMeters,
            end.Y * FeetToMeters);
    }

    /// <summary>Reads the horizontal curves of a railing path as wall-sweep segments.</summary>
    private static List<HostSegment> ReadRailingSegments(Element element)
    {
        var segments = new List<HostSegment>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (element is not Railing railing) return segments;

        foreach (Curve curve in railing.GetPath())
        {
            if (curve is not (Line or Arc)) continue;
            if (!IsHorizontal(curve)) continue;

            var start = curve.GetEndPoint(0);
            var end = curve.GetEndPoint(1);
            var signature = EdgeReader.SignatureOf(start, end);
            if (!seen.Add(signature)) continue;
            segments.AddRange(SplitSegments(curve));
        }

        return segments;
    }

    /// <summary>
    ///     Splits an arc that spans more than a half circle into two arcs. Revit rejects such an arc as the
    ///     location curve of a wall (`The curve argument is not valid for wall creation`), so a round
    ///     contour or a nearly closed edge would otherwise lose its profile; each half becomes its own host
    ///     wall and its own sweep.
    /// </summary>
    private static IEnumerable<HostSegment> SplitSegments(Curve curve)
    {
        if (curve is not Arc arc)
        {
            yield return new HostSegment(curve);
            yield break;
        }

        var start = arc.GetEndPoint(0);
        var end = arc.GetEndPoint(1);
        var closed = start.DistanceTo(end) <= ToleranceFeet;
        var overHalf = arc.Length > Math.PI * arc.Radius + ToleranceFeet;
        if (!closed && !overHalf)
        {
            yield return new HostSegment(curve);
            yield break;
        }

        var middle = arc.Evaluate(0.5, true);
        yield return new HostSegment(Arc.Create(start, middle, arc.Evaluate(0.25, true)));
        yield return new HostSegment(Arc.Create(middle, end, arc.Evaluate(0.75, true)));
    }

    /// <summary>
    ///     Creates the host wall of the contour/path segment. Its top lies on <see cref="ElementSection.ProfileZFeet" />,
    ///     the height approximates the source element section, so the host wall and its profile look like the
    ///     source roof/railing section.
    /// </summary>
    private static Wall? CreateHostWall(
        Document document,
        WallType hostType,
        Level level,
        HostSegment segment,
        ElementSection section)
    {
        // The profile sits on the contour edge itself: the host top is the segment elevation, and the host
        // wall fills the section downwards. For a bottom edge this keeps the profile on the eave, for a
        // contour edge — on that edge; the host never lifts the profile above the source contour.
        var heightFeet = Math.Max(segment.MidZ - section.BaseZFeet, MinimumHostWallHeightFeet);
        var baseZ = segment.MidZ - heightFeet;
        var curve = PlaceCurveAtElevation(segment.CreateCurve(), baseZ);
        // The host wall base offset is measured from the level's project elevation, the same coordinate
        // space as the segment; Level.Elevation uses the project base point and shifts the host.
        var offsetFeet = baseZ - level.ProjectElevation;
        return Wall.Create(
            document,
            curve,
            hostType.Id,
            level.Id,
            heightFeet,
            offsetFeet,
            false,
            false);
    }

    /// <summary>
    ///     Resolves the dedicated host wall type for the source section thickness: an existing type of that
    ///     name is reused, otherwise it is duplicated from the selected/base wall type and reduced to one
    ///     layer of the section thickness. The «Код по классификатору» type parameter is set to 999 on
    ///     every host type, so the auxiliary walls can be filtered out.
    /// </summary>
    private static WallType ResolveHostWallType(
        Document document,
        AppSettings settings,
        double thicknessMm,
        IDictionary<int, WallType> hostTypes)
    {
        var roundedThickness = (int)Math.Round(thicknessMm);
        if (roundedThickness < 1) roundedThickness = 1;
        if (roundedThickness > 1000) roundedThickness = 1000;
        if (hostTypes.TryGetValue(roundedThickness, out var cached)) return cached;

        var wallTypes = new FilteredElementCollector(document)
            .OfClass(typeof(WallType))
            .Cast<WallType>()
            .ToList();
        var name = HostWallTypeName
                   + " ("
                   + roundedThickness.ToString(CultureInfo.InvariantCulture)
                   + " мм)";
        var existing = wallTypes.FirstOrDefault(type => type.Name == name);
        if (existing is not null)
        {
            ApplyHostClassifier(existing);
            hostTypes[roundedThickness] = existing;
            return existing;
        }

        WallType? baseType = null;
        if (ElementIdCompat.TryCreate(settings.WallTypeId, out var configuredId) && configuredId is not null)
            baseType = document.GetElement(configuredId) as WallType;

        if (baseType is null || baseType.Kind != WallKind.Basic)
            baseType = wallTypes.FirstOrDefault(type => type.Kind == WallKind.Basic);
        if (baseType is null)
            throw new InvalidOperationException("в документе нет базового типа стены");

        var hostType = (WallType)baseType.Duplicate(name);
        var structure = hostType.GetCompoundStructure();
        if (structure is not null)
        {
            var layers = structure.GetLayers();
            var function = layers.Count > 0 ? layers[0].Function : MaterialFunctionAssignment.Structure;
            var material = layers.Count > 0 ? layers[0].MaterialId : ElementId.InvalidElementId;
            structure.SetLayers(new List<CompoundStructureLayer>
            {
                new(roundedThickness / 304.8, function, material)
            });
            hostType.SetCompoundStructure(structure);
        }

        ApplyHostClassifier(hostType);
        hostTypes[roundedThickness] = hostType;
        return hostType;
    }

    /// <summary>Writes «Код по классификатору» = 999 into the host wall type when the parameter exists.</summary>
    private static void ApplyHostClassifier(WallType hostType)
    {
        var parameter = hostType.LookupParameter("Код по классификатору");
        if (parameter is null || parameter.IsReadOnly || parameter.StorageType != StorageType.String) return;

        parameter.Set(HostWallClassifier);
    }

    /// <summary>
    ///     Reads the source element section: the host wall thickness comes from the source type «Толщина»,
    ///     the host height and top come from the element body/section; the profile sits on the host top.
    /// </summary>
    private static ElementSection ReadSection(Document document, Element element, AppSettings settings)
    {
        var bounds = element.get_BoundingBox(null);
        var minimumZ = bounds?.Min.Z ?? 0;
        var maximumZ = bounds?.Max.Z ?? minimumZ;
        var profileZ = maximumZ;

        if (element is Railing railing)
        {
            try
            {
                foreach (Curve curve in railing.GetPath())
                {
                    var curveZ = Math.Max(curve.GetEndPoint(0).Z, curve.GetEndPoint(1).Z);
                    if (curveZ > profileZ) profileZ = curveZ;
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // A railing without a readable path keeps the bounding-box top.
            }
        }

        var thicknessMm = ReadThicknessMm(document, element) ?? settings.EdgeWallThicknessMm;
        if (thicknessMm <= 0) thicknessMm = 10;
        var heightFeet = Math.Max(profileZ - minimumZ, MinimumHostWallHeightFeet);
        return new ElementSection(thicknessMm, minimumZ, profileZ, heightFeet);
    }

    /// <summary>Reads the «Толщина» parameter of the source type, in millimetres.</summary>
    private static double? ReadThicknessMm(Document document, Element element)
    {
        var type = document.GetElement(element.GetTypeId());
        var parameter = type?.LookupParameter("Толщина");
        if (parameter is null) return null;

        try
        {
            var text = parameter.AsValueString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                var normalized = text.Replace(',', '.');
                if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var fromText)
                    && fromText > 0
                    && fromText < 2000)
                {
                    return fromText;
                }
            }
        }
        catch (InvalidOperationException)
        {
            // Fall through to the internal value.
        }

        try
        {
            var internalValue = parameter.AsDouble();
            var fromInternal = internalValue * 304.8;
            if (fromInternal > 0 && fromInternal < 2000) return fromInternal;
        }
        catch (InvalidOperationException)
        {
            // A parameter without a numeric value does not describe the thickness.
        }

        return null;
    }

    /// <summary>
    ///     Finds an existing host wall of the dedicated type exactly on the segment plan line and at the
    ///     segment elevation. The elevation matters: the roofs of several floors may repeat the same contour
    ///     in plan, and the profile of the upper floor must not reuse the host of the lower one.
    /// </summary>
    private static Wall? FindHostWall(IEnumerable<Wall> hostWalls, HostSegment segment)
    {
        var planSignature = PlanSignature(segment.Start, segment.End);
        foreach (var wall in hostWalls)
        {
            if (wall.Location is not LocationCurve location) continue;
            var curve = location.Curve;
            var signature = PlanSignature(curve.GetEndPoint(0), curve.GetEndPoint(1));
            if (!string.Equals(signature, planSignature, StringComparison.Ordinal)) continue;

            var top = wall.get_BoundingBox(null)?.Max.Z;
            if (top is null || Math.Abs(top.Value - segment.MidZ) <= ToleranceFeet) return wall;
        }

        return null;
    }

    /// <summary>Parses the stored edge mode; an unknown value behaves as the bottom mode.</summary>
    private static EdgeMode ParseEdgeMode(int storedMode) => storedMode == (int)EdgeMode.Contour ? EdgeMode.Contour : EdgeMode.Bottom;

    /// <summary>Resolves the level of the source element or the fallback configured/first level.</summary>
    private static Level? ResolveLevel(Document document, Element element, AppSettings settings)
    {
        var elementLevel = document.GetElement(element.LevelId) as Level;
        if (elementLevel is not null) return elementLevel;

        if (ElementIdCompat.TryCreate(settings.LevelId, out var configuredId) && configuredId is not null)
        {
            var configuredLevel = document.GetElement(configuredId) as Level;
            if (configuredLevel is not null) return configuredLevel;
        }

        return new FilteredElementCollector(document).OfClass(typeof(Level)).Cast<Level>().FirstOrDefault();
    }

    /// <summary>
    ///     Reuses the sweeps already standing on the wall: a repeated run does not create a second profile of
    ///     the same element and renames the profile type of the existing sweep to the source element type.
    ///     On a helper host every sweep is a plugin profile — the host exists for it; on a real wall only a
    ///     plugin profile (marked in Extensible Storage) or a profile of the selected base type (built by an
    ///     earlier plugin version, before the per-element types) counts, so a cornice the user drew on that
    ///     wall does not block the run.
    /// </summary>
    /// <param name="document">The document of the run.</param>
    /// <param name="host">The wall the profile would be hosted by.</param>
    /// <param name="baseSweepType">The selected «Выступающие профили» type of the run.</param>
    /// <param name="elementType">
    ///     The profile type named after the source element, resolved only when an existing profile is renamed.
    /// </param>
    /// <param name="isHelperHost">Whether the host is a plugin host wall of the contour mode.</param>
    /// <returns><see langword="true" /> when the wall already carries a profile of this element.</returns>
    private static bool ReuseExistingSweeps(
        Document document,
        Wall host,
        ElementType baseSweepType,
        Func<ElementType> elementType,
        bool isHelperHost)
    {
        var reused = false;
        var targetType = default(ElementType);
        foreach (var sweep in DependentSweeps(document, host))
        {
            var isPluginSweep = isHelperHost
                                || ProfileHostMarks.HasMark(sweep)
                                || ElementIdCompat.ToLong(sweep.GetTypeId()) == ElementIdCompat.ToLong(baseSweepType.Id);
            if (!isPluginSweep) continue;

            reused = true;
            targetType ??= elementType();
            if (ElementIdCompat.ToLong(sweep.GetTypeId()) == ElementIdCompat.ToLong(targetType.Id)) continue;

            try
            {
                sweep.ChangeTypeId(targetType.Id);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // A profile that cannot change its type stays on its own type; the run still does not
                // duplicate it.
            }
        }

        return reused;
    }

    /// <summary>The wall sweeps the wall carries.</summary>
    private static List<WallSweep> DependentSweeps(Document document, Wall host) =>
        host.GetDependentElements(new ElementCategoryFilter(BuiltInCategory.OST_Cornices))
            .Select(document.GetElement)
            .OfType<WallSweep>()
            .ToList();

    /// <summary>The canonical signature of a wall path, stored on the profile it carries.</summary>
    private static string WallSignature(Wall wall)
    {
        if (wall.Location is not LocationCurve location) return "wall:" + ElementIdCompat.ToLong(wall.Id);

        var curve = location.Curve;
        return EdgeReader.SignatureOf(curve.GetEndPoint(0), curve.GetEndPoint(1));
    }

    /// <summary>
    ///     Resolves the profile type of the source element: the «Выступающие профили» type named after the
    ///     element the profile is built for. The type is created as a copy of the selected type (the profile
    ///     shape and the type parameters are inherited) and reused when it already exists, so a repeated run
    ///     neither creates a second type nor loses the type parameters of the previous run.
    /// </summary>
    /// <param name="document">The document of the run.</param>
    /// <param name="baseType">The selected «Выступающие профили» type of the run.</param>
    /// <param name="source">The element the profiles are built for.</param>
    /// <param name="cache">The types by source element name, shared by the whole run.</param>
    private ElementType ResolveProfileType(
        Document document,
        ElementType baseType,
        SourceElementInfo source,
        IDictionary<string, ElementType> cache)
    {
        var name = ProfileTypeName(source);
        if (name.Length == 0) return baseType;
        if (cache.TryGetValue(name, out var cached)) return cached;

        ElementType? resolved = new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_Cornices)
            .WhereElementIsElementType()
            .OfType<ElementType>()
            .FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
        if (resolved is null)
        {
            try
            {
                resolved = baseType.Duplicate(name) as ElementType;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException exception)
            {
                _logger.LogWarning(exception, "WallByFace: не удалось создать типоразмер выступающего профиля «{Name}».", name);
            }
        }

        cache[name] = resolved ?? baseType;
        return cache[name];
    }

    /// <summary>The profile type name of an element: its name, or the type name when the name is empty.</summary>
    private static string ProfileTypeName(SourceElementInfo source)
    {
        if (!string.IsNullOrWhiteSpace(source.Name)) return source.Name.Trim();
        return string.IsNullOrWhiteSpace(source.TypeName) ? string.Empty : source.TypeName.Trim();
    }

    /// <summary>Creates one wall sweep on the top of the host wall.</summary>
    private static WallSweep? CreateSweep(Wall host, ElementType sweepType, double distanceFeet)
    {
        var info = new WallSweepInfo(WallSweepType.Sweep, false)
        {
            WallSweepOrientation = WallSweepOrientation.Perpendicular,
            DistanceMeasuredFrom = DistanceMeasuredFrom.Base,
            Distance = distanceFeet,
            WallOffset = 0,
            CutsWall = false
        };

        return WallSweep.Create(host, sweepType.Id, info);
    }

    /// <summary>
    ///     The distance of the wall top from the base plane of the wall, in feet. The sweep distance is
    ///     measured from the wall base plane — the level elevation of a level-based wall, not its base
    ///     offset from the level: a host wall whose base stands below the level has a negative distance to
    ///     its top. A distance taken as the bare wall height puts the sweep outside the wall; Revit then
    ///     draws an arc sweep as a full-circle ring (and the whole run can be rejected on commit).
    /// </summary>
    private static double SweepDistanceFeet(Wall host)
    {
        var bounds = host.get_BoundingBox(null);
        if (bounds is null || host.Location is not LocationCurve location) return ReadWallHeight(host);

        return bounds.Max.Z - location.Curve.GetEndPoint(0).Z;
    }

    /// <summary>Deletes host walls only when no profile was created from them.</summary>
    private static void DeleteUnusedHosts(Document document, IReadOnlyList<Wall> hosts)
    {
        if (hosts.Count == 0) return;
        try
        {
            document.Delete(hosts.Select(wall => wall.Id).ToList());
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException exception)
        {
            // The host walls are only an implementation detail; a failed cleanup must not fail the row.
            _ = exception;
        }
    }

    /// <summary>Moves a horizontal curve to the given elevation.</summary>
    private static Curve PlaceCurveAtElevation(Curve curve, double elevationFeet)
    {
        var startZ = curve.GetEndPoint(0).Z;
        if (Math.Abs(startZ - elevationFeet) <= 1e-9) return curve;
        return curve.CreateTransformed(Transform.CreateTranslation(new XYZ(0, 0, elevationFeet - startZ)));
    }

    /// <summary>The canonical XY signature of a segment: the host wall is translated in Z, so only XY is comparable.</summary>
    private static string PlanSignature(XYZ start, XYZ end) =>
        EdgeReader.SignatureOf(new XYZ(start.X, start.Y, 0), new XYZ(end.X, end.Y, 0));

    /// <summary>Tells whether the whole curve lies in a horizontal plane.</summary>
    private static bool IsHorizontal(Curve curve)
    {
        var points = curve.Tessellate();
        if (points.Count == 0) return false;
        var firstZ = points[0].Z;
        return points.All(point => Math.Abs(point.Z - firstZ) <= ToleranceFeet);
    }

    /// <summary>
    ///     The height of the wall, in feet: the unconnected-height parameter is the top of the sweep; when
    ///     the wall is attached at the top (the parameter is zero) the bounding box gives the height.
    /// </summary>
    private static double ReadWallHeight(Wall wall)
    {
        var parameter = wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM);
        var height = parameter?.AsDouble() ?? 0;
        if (height > 0) return height;

        var bounds = wall.get_BoundingBox(null);
        return bounds is null ? 0 : bounds.Max.Z - bounds.Min.Z;
    }

    private static string Describe(Autodesk.Revit.Exceptions.ApplicationException exception) =>
        string.IsNullOrWhiteSpace(exception.Message) ? exception.GetType().Name : exception.Message;

    /// <summary>The section of the source element the host wall approximates.</summary>
    private readonly struct ElementSection
    {
        /// <summary>Stores the section values.</summary>
        /// <param name="thicknessMm">The thickness of the host wall, in millimetres.</param>
        /// <param name="baseZFeet">The bottom of the source element, in feet.</param>
        /// <param name="profileZFeet">The highest point of the source element, in feet.</param>
        /// <param name="heightFeet">The approximate source section height, in feet.</param>
        public ElementSection(double thicknessMm, double baseZFeet, double profileZFeet, double heightFeet)
        {
            ThicknessMm = thicknessMm;
            BaseZFeet = baseZFeet;
            ProfileZFeet = profileZFeet;
            HeightFeet = heightFeet;
        }

        /// <summary>The bottom of the source element, in feet.</summary>
        public double BaseZFeet { get; }

        /// <summary>The thickness of the host wall, in millimetres.</summary>
        public double ThicknessMm { get; }

        /// <summary>The elevation of the host top and of the sweep, in feet.</summary>
        public double ProfileZFeet { get; }

        /// <summary>The host wall height and the sweep distance from the base, in feet.</summary>
        public double HeightFeet { get; }
    }

    /// <summary>One horizontal line/arc of the roof bottom contour or the railing path.</summary>
    private sealed class HostSegment
    {
        /// <summary>
        ///     Snapshots one curve as plain points so it survives document regeneration. The snapshot is
        ///     flattened to one elevation: a read edge may be a few thousandths of a millimetre off the
        ///     horizontal plane while still counting as horizontal, and <c>Wall.Create</c> rejects a curve
        ///     whose ends sit at different elevations (`The curve argument is not valid for wall creation`).
        /// </summary>
        /// <param name="curve">The line or arc to snapshot.</param>
        public HostSegment(Curve curve)
        {
            IsArc = curve is Arc;
            var start = curve.GetEndPoint(0);
            var end = curve.GetEndPoint(1);
            var mid = curve.Evaluate(0.5, true);
            var elevation = (start.Z + end.Z + mid.Z) / 3.0;
            Start = new XYZ(start.X, start.Y, elevation);
            End = new XYZ(end.X, end.Y, elevation);
            Mid = new XYZ(mid.X, mid.Y, elevation);
            LengthFeet = curve.Length;
            Signature = EdgeReader.SignatureOf(Start, End);
        }

        /// <summary>The start point of the segment.</summary>
        public XYZ Start { get; }

        /// <summary>The middle point of the segment; for an arc it lies on the arc.</summary>
        public XYZ Mid { get; }

        /// <summary>The end point of the segment.</summary>
        public XYZ End { get; }

        /// <summary>Whether the segment is an arc.</summary>
        public bool IsArc { get; }

        /// <summary>The segment length in feet.</summary>
        public double LengthFeet { get; }

        /// <summary>The canonical signature of the segment endpoints.</summary>
        public string Signature { get; }

        /// <summary>The elevation of the segment middle, in feet.</summary>
        public double MidZ => Mid.Z;

        /// <summary>Recreates the curve from the stored points; the original curve is invalid after regeneration.</summary>
        public Curve CreateCurve() => IsArc
            // Arc.Create(end0, end1, pointOnArc): the third argument must be the mid point, otherwise
            // the arc bulges the other way (inward) and the profile no longer follows the roof contour.
            ? Arc.Create(Start, End, Mid)
            : Line.CreateBound(Start, End);
    }

    /// <summary>A host wall with the segment it was built for.</summary>
    private sealed class PlannedSweep
    {
        /// <summary>Stores the host wall and the segment it covers.</summary>
        /// <param name="host">The host wall.</param>
        /// <param name="segment">The source contour/path segment.</param>
        public PlannedSweep(Wall host, HostSegment segment)
        {
            Host = host;
            Segment = segment;
        }

        /// <summary>The host wall.</summary>
        public Wall Host { get; }

        /// <summary>The source segment.</summary>
        public HostSegment Segment { get; }
    }
}
