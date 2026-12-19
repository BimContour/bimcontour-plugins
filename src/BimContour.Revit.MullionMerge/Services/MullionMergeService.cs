using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.MullionMerge.Core.Definitions;
using BimContour.Revit.MullionMerge.Core.Geometry;
using BimContour.Revit.MullionMerge.Core.Planning;
using BimContour.Revit.MullionMerge.Core.Results;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.MullionMerge.Services;

/// <summary>
///     Revit half of «Импост в панель»: reads curtain walls of the selected type, matches the
///     configured panel/mullion type triple, deletes the single interior horizontal grid line and
///     verifies that the original lower panel survives and fills the opening without moving the wall.
/// </summary>
public sealed class MullionMergeService
{
    private const double MmPerFoot = 304.8;
    private const double PanelAssignmentToleranceMm = 5.0;
    private const string GroupedWallMessage = "Витраж входит в группу — не изменяется.";

    private readonly ILogger<MullionMergeService> _logger;
    private readonly MergeRuleEvaluator _evaluator = new();

    public MullionMergeService(ILogger<MullionMergeService> logger)
    {
        _logger = logger;
    }

    /// <summary>Lists curtain-wall types that have instances in the document.</summary>
    public IReadOnlyList<CurtainWallTypeInfo> ListCurtainWallTypes(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var counts = new Dictionary<long, int>();
        foreach (var wall in document.CollectElements().OfClass<Wall>().ToElements().Cast<Wall>())
        {
            if (wall.CurtainGrid is null) continue;
            var typeId = ElementIdCompat.ToLong(wall.GetTypeId());
            if (typeId <= 0) continue;
            counts.TryGetValue(typeId, out var count);
            counts[typeId] = count + 1;
        }

        var result = new List<CurtainWallTypeInfo>(counts.Count);
        foreach (var pair in counts)
        {
            if (!ElementIdCompat.TryCreate(pair.Key, out var typeId) || typeId is null) continue;
            var typeName = document.GetElement(typeId)?.Name?.Trim() ?? string.Empty;
            if (typeName.Length == 0) continue;
            result.Add(new CurtainWallTypeInfo(pair.Key, typeName, pair.Value));
        }

        result.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name));
        return result;
    }

    /// <summary>Lists curtain-wall panel types that have instances in the document.</summary>
    public IReadOnlyList<CurtainWallTypeInfo> ListCurtainWallPanelTypes(Document document)
        => ListCurtainWallElementTypes(document, BuiltInCategory.OST_CurtainWallPanels);

    /// <summary>Lists curtain-wall mullion types that have instances in the document.</summary>
    public IReadOnlyList<CurtainWallTypeInfo> ListCurtainWallMullionTypes(Document document)
        => ListCurtainWallElementTypes(document, BuiltInCategory.OST_CurtainWallMullions);

    private static IReadOnlyList<CurtainWallTypeInfo> ListCurtainWallElementTypes(Document document, BuiltInCategory category)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var counts = new Dictionary<long, int>();
        foreach (var element in document.CollectElements().OfCategories(category).Instances().ToElements())
        {
            var typeId = ElementIdCompat.ToLong(element.GetTypeId());
            if (typeId <= 0) continue;
            counts.TryGetValue(typeId, out var count);
            counts[typeId] = count + 1;
        }

        var result = new List<CurtainWallTypeInfo>(counts.Count);
        foreach (var pair in counts)
        {
            if (!ElementIdCompat.TryCreate(pair.Key, out var typeId) || typeId is null) continue;
            var typeName = document.GetElement(typeId)?.Name?.Trim() ?? string.Empty;
            if (typeName.Length == 0) continue;
            result.Add(new CurtainWallTypeInfo(pair.Key, typeName, pair.Value));
        }

        result.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name));
        return result;
    }

    public MergeRunResult Apply(
        Document document,
        long curtainWallTypeId,
        string curtainWallTypeName,
        MergeRule rule,
        Action<string, int, int>? progress = null)
    {
        return Apply(document, curtainWallTypeId, curtainWallTypeName, rule, MergeProcessingScope.All, progress);
    }

    /// <summary>
    ///     Applies the merge rule to curtain walls of <paramref name="curtainWallTypeId" /> in the active
    ///     document whose planned chains fit <paramref name="processingScope" />. All changes share one
    ///     outer transaction and are committed once; a per-wall subtransaction rolls back only the failed wall.
    /// </summary>
    public MergeRunResult Apply(
        Document document,
        long curtainWallTypeId,
        string curtainWallTypeName,
        MergeRule rule,
        MergeProcessingScope processingScope,
        Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (rule is null) throw new ArgumentNullException(nameof(rule));
        if (string.IsNullOrWhiteSpace(curtainWallTypeName)) throw new ArgumentException("Type name is empty.", nameof(curtainWallTypeName));
        if (!Enum.IsDefined(typeof(MergeProcessingScope), processingScope))
            throw new ArgumentOutOfRangeException(nameof(processingScope));
        if (document.IsReadOnly) throw new InvalidOperationException("Документ открыт только для чтения.");

        var walls = document.CollectElements().OfClass<Wall>().ToElements().Cast<Wall>()
            .Where(wall => wall.CurtainGrid is not null
                           && ElementIdCompat.ToLong(wall.GetTypeId()) == curtainWallTypeId)
            .OrderBy(wall => ElementIdCompat.ToLong(wall.Id))
            .ToList();

        var rows = new Dictionary<long, MergeReportRow>(walls.Count);
        var plans = new List<MergePlan>();
        var typeNames = new Dictionary<long, string>();

        string ReadTypeName(Element element)
        {
            var typeId = ElementIdCompat.ToLong(element.GetTypeId());
            if (typeId <= 0) return string.Empty;
            if (typeNames.TryGetValue(typeId, out var cached)) return cached;
            var name = ElementIdCompat.TryCreate(typeId, out var id) && id is not null
                ? document.GetElement(id)?.Name?.Trim() ?? string.Empty
                : string.Empty;
            typeNames[typeId] = name;
            return name;
        }

        var allPanels = new List<PanelGeometry>();
        foreach (var element in document.CollectElements()
                     .OfCategories(BuiltInCategory.OST_CurtainWallPanels)
                     .Instances()
                     .ToElements())
        {
            var box = element.get_BoundingBox(null);
            if (box is null) continue;
            allPanels.Add(new PanelGeometry(
                ElementIdCompat.ToLong(element.Id),
                ReadTypeName(element),
                ToBox(box)));
        }

        var scanned = 0;
        var scannedTotal = walls.Count;
        foreach (var wall in walls)
        {
            scanned++;
            if (scanned == 1 || scanned % 20 == 0 || scanned == scannedTotal)
                progress?.Invoke("Поиск подходящих витражей…", scanned, scannedTotal);

            var wallId = ElementIdCompat.ToLong(wall.Id);
            try
            {
                var linePlans = EvaluateWall(document, wall, allPanels, rule, ReadTypeName, out var wallTypeName, out var skipReason);
                if (linePlans.Count == 0)
                {
                    rows[wallId] = Skipped(wallId, wallTypeName, skipReason);
                    continue;
                }

                var planScope = ClassifyProcessingScope(linePlans);
                if (processingScope != MergeProcessingScope.All && planScope != processingScope)
                {
                    rows[wallId] = Skipped(wallId, wallTypeName, ScopeSkippedMessage(planScope));
                    continue;
                }

                if (wall.GroupId != ElementId.InvalidElementId)
                {
                    rows[wallId] = Skipped(wallId, wallTypeName, GroupedWallMessage);
                    continue;
                }

                plans.Add(new MergePlan(
                    wallId,
                    wallTypeName,
                    linePlans));
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "MullionMerge: не удалось проверить витраж {WallId}.", wallId);
                rows[wallId] = new MergeReportRow(
                    wallId,
                    curtainWallTypeName,
                    MergeStatus.Error,
                    "Ошибка проверки: " + exception.Message,
                    Array.Empty<long>());
            }
        }

        if (plans.Count == 0)
        {
            progress?.Invoke("Подходящих витражей нет.", scannedTotal, scannedTotal);
            return new MergeRunResult(curtainWallTypeName, OrderedRows(walls, rows));
        }

        var eligible = new List<MergePlan>(plans.Count);
        var prepared = 0;
        foreach (var plan in plans)
        {
            prepared++;
            progress?.Invoke("Проверка рабочих наборов…", prepared, plans.Count);
            var checkoutError = TryPrepareWorksets(document, plan);
            if (checkoutError is not null)
            {
                rows[plan.WallId] = Skipped(plan.WallId, plan.WallTypeName, checkoutError);
                continue;
            }

            eligible.Add(plan);
        }

        if (eligible.Count == 0)
        {
            progress?.Invoke("Изменять нечего.", 0, 0);
            return new MergeRunResult(curtainWallTypeName, OrderedRows(walls, rows));
        }

        if (TryApplyBulk(document, eligible, rows, progress, rule.GeometryToleranceMm))
        {
            _logger.LogInformation(
                "MullionMerge: тип «{TypeName}», витражей {Total}, изменено {Applied}, пропущено {Skipped}, ошибок {Errors}.",
                curtainWallTypeName,
                walls.Count,
                rows.Values.Count(row => row.Status == MergeStatus.Applied),
                rows.Values.Count(row => row.Status == MergeStatus.Skipped),
                rows.Values.Count(row => row.Status == MergeStatus.Error));
            return new MergeRunResult(curtainWallTypeName, OrderedRows(walls, rows));
        }

        _logger.LogInformation(
            "MullionMerge: пакетное удаление не прошло проверку — перехожу к отдельным подтранзакциям ({Count}).",
            eligible.Count);
        var failures = new CurtainWallFailurePreprocessor();
        using var transaction = new Transaction(document, MergeDefaults.TransactionName);
        try
        {
            transaction.Start();
            var options = transaction.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(failures);
            options.SetDelayedMiniWarnings(false);
            options.SetForcedModalHandling(false);
            options.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(options);

            var processed = 0;
            foreach (var plan in eligible)
            {
                processed++;
                progress?.Invoke("Удаление импостов и объединение панелей…", processed, eligible.Count);
                using var subTransaction = new SubTransaction(document);
                subTransaction.Start();
                try
                {
                    var message = ExecutePlan(document, plan, rule.GeometryToleranceMm);
                    var subStatus = subTransaction.Commit();
                    if (subStatus != TransactionStatus.Committed)
                        throw new InvalidOperationException("Операция витража не зафиксирована во внутренней транзакции.");

                    rows[plan.WallId] = new MergeReportRow(
                        plan.WallId,
                        plan.WallTypeName,
                        MergeStatus.Applied,
                        message,
                        plan.PreservedPanelIds);
                }
                catch (Exception exception)
                {
                    try
                    {
                        if (subTransaction.GetStatus() == TransactionStatus.Started) subTransaction.RollBack();
                    }
                    catch (Exception)
                    {
                        // Revit may already have closed the subtransaction.
                    }

                    _logger.LogError(exception, "MullionMerge: витраж {WallId} отменён из-за ошибки.", plan.WallId);
                    rows[plan.WallId] = new MergeReportRow(
                        plan.WallId,
                        plan.WallTypeName,
                        MergeStatus.Error,
                        "Не удалось изменить: " + exception.Message,
                        Array.Empty<long>());
                }
            }

            progress?.Invoke("Фиксация изменений…", eligible.Count, eligible.Count);
            var status = transaction.Commit();
            if (status != TransactionStatus.Committed)
            {
                var detail = "Общая транзакция не зафиксирована — изменения отменены.";
                if (failures.Errors.Count > 0) detail += " " + string.Join(" | ", failures.Errors);
                MarkAppliedAsErrors(rows, eligible, detail);
                _logger.LogWarning("MullionMerge: общая транзакция откатана. {Detail}", detail);
            }
            else if (failures.Warnings.Count > 0)
            {
                _logger.LogInformation(
                    "MullionMerge: предупреждений Revit подавлено: {Count}; {Warnings}.",
                    failures.Warnings.Count,
                    string.Join(" | ", failures.Warnings));
            }
        }
        catch (Exception exception)
        {
            try
            {
                if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
            }
            catch (Exception)
            {
                // Transaction may already be closed by Revit.
            }

            MarkAppliedAsErrors(rows, eligible, "Не удалось выполнить транзакцию: " + exception.Message);
            _logger.LogError(exception, "MullionMerge: общая транзакция не выполнена.");
        }

        _logger.LogInformation(
            "MullionMerge: тип «{TypeName}», витражей {Total}, изменено {Applied}, пропущено {Skipped}, ошибок {Errors}.",
            curtainWallTypeName,
            walls.Count,
            rows.Values.Count(row => row.Status == MergeStatus.Applied),
            rows.Values.Count(row => row.Status == MergeStatus.Skipped),
            rows.Values.Count(row => row.Status == MergeStatus.Error));
        return new MergeRunResult(curtainWallTypeName, OrderedRows(walls, rows));
    }

    private static MergeProcessingScope ClassifyProcessingScope(IReadOnlyList<LinePlan> lines)
    {
        var segments = lines.SelectMany(line => line.Segments).ToList();
        if (lines.Any(line => !line.RemoveWholeLine)) return MergeProcessingScope.Complex;
        if (segments.All(segment => segment.Direction == MergeDirection.Up)) return MergeProcessingScope.TopOnly;
        if (segments.All(segment => segment.Direction == MergeDirection.Down)) return MergeProcessingScope.BottomOnly;
        return MergeProcessingScope.Complex;
    }

    private static string ScopeSkippedMessage(MergeProcessingScope planScope) => planScope switch
    {
        MergeProcessingScope.TopOnly => "Не входит в выбранный вариант обработки: удаляемая панель только сверху.",
        MergeProcessingScope.BottomOnly => "Не входит в выбранный вариант обработки: удаляемая панель только снизу.",
        _ => "Не входит в выбранный вариант обработки: сложный витраж (частичные цепочки или несколько направлений)."
    };

    private IReadOnlyList<LinePlan> EvaluateWall(
        Document document,
        Wall wall,
        IReadOnlyList<PanelGeometry> allPanels,
        MergeRule rule,
        Func<Element, string> readTypeName,
        out string wallTypeName,
        out string skipReason)
    {
        skipReason = string.Empty;
        wallTypeName = readTypeName(wall);
        var wallBoxRevit = wall.get_BoundingBox(null)
                           ?? throw new InvalidOperationException("У витража нет габаритов.");
        var wallBox = ToBox(wallBoxRevit);
        var grid = wall.CurtainGrid ?? throw new InvalidOperationException("У стены нет сетки витража.");

        var containedPanels = allPanels
            .Where(panel => IsContained(panel.Bounds, wallBox, PanelAssignmentToleranceMm))
            .ToList();
        var centeredPanels = allPanels
            .Where(panel => HasCenterInside(panel.Bounds, wallBox))
            .ToList();

        var lines = new List<LineInfo>();
        foreach (var gridLineId in grid.GetUGridLineIds())
        {
            if (document.GetElement(gridLineId) is not CurtainGridLine gridLine) continue;
            var curve = gridLine.FullCurve;
            var startZ = Mm(curve.GetEndPoint(0).Z);
            var endZ = Mm(curve.GetEndPoint(1).Z);
            lines.Add(new LineInfo(
                ElementIdCompat.ToLong(gridLineId),
                startZ,
                endZ,
                (startZ + endZ) / 2,
                Curves(gridLine.ExistingSegmentCurves),
                Curves(gridLine.SkippedSegmentCurves).Length));
        }

        var mullions = new List<MullionGeometry>();
        foreach (var mullionId in grid.GetMullionIds())
        {
            if (document.GetElement(mullionId) is not Mullion mullion) continue;
            var curve = mullion.LocationCurve;
            if (curve is null) continue;
            var start = curve.GetEndPoint(0);
            var end = curve.GetEndPoint(1);
            mullions.Add(new MullionGeometry(
                ElementIdCompat.ToLong(mullionId),
                readTypeName(mullion),
                Mm(start.X),
                Mm(start.Y),
                Mm(start.Z),
                Mm(end.X),
                Mm(end.Y),
                Mm(end.Z)));
        }

        var wallId = ElementIdCompat.ToLong(wall.Id);
        var selections = new Dictionary<(long LineId, int SegmentIndex), SegmentSelection>();
        CollectSegmentSelections(wallId, wallTypeName, wallBox, lines, mullions, containedPanels, rule, selections);
        CollectSegmentSelections(wallId, wallTypeName, wallBox, lines, mullions, centeredPanels, rule, selections);
        if (selections.Count == 0)
        {
            var grammar = BuildNonPanelSnapshot(document, wall, grid, wallBox, wallTypeName, readTypeName);
            var explanation = _evaluator.Evaluate(WithPanels(grammar, containedPanels), rule, rule.GeometryToleranceMm);
            skipReason = string.IsNullOrWhiteSpace(explanation.Reason)
                ? "Нет подходящих сегментов линии сетки."
                : explanation.Reason;
            return Array.Empty<LinePlan>();
        }

        var result = new List<LinePlan>();
        var unionPanels = containedPanels.Concat(centeredPanels)
            .GroupBy(panel => panel.Id)
            .Select(group => group.First())
            .ToList();
        foreach (var lineGroup in selections.Values.GroupBy(selection => selection.LineId))
        {
            var line = lines.First(item => item.Id == lineGroup.Key);
            var chosen = lineGroup.OrderBy(item => item.SegmentIndex).ToList();
            var wholeLine = chosen.Count == line.ExistingSegments.Length;
            var untouchedPanelIds = new List<long>();
            var untouchedMullionIds = new List<long>();
            if (!wholeLine)
            {
                var chosenIndices = new HashSet<int>(chosen.Select(item => item.SegmentIndex));
                for (var index = 0; index < line.ExistingSegments.Length; index++)
                {
                    if (chosenIndices.Contains(index)) continue;
                    var geometry = GeometryFromCurve(line.ExistingSegments[index]);
                    untouchedPanelIds.AddRange(unionPanels
                        .Where(panel => IsPlanCenterInside(panel.Bounds, geometry, 1.0))
                        .Select(panel => panel.Id));
                    untouchedMullionIds.AddRange(mullions
                        .Where(mullion => IsMullionOnSegment(mullion, line.Elevation, geometry, rule.GeometryToleranceMm))
                        .Select(mullion => mullion.Id));
                }

                var selectedLowerOrUpper = new HashSet<long>();
                var selectedMullions = new HashSet<long>();
                foreach (var selection in chosen)
                {
                    selectedLowerOrUpper.Add(selection.LowerPanelId);
                    selectedLowerOrUpper.Add(selection.UpperPanelId);
                    foreach (var mullionId in selection.MullionIds) selectedMullions.Add(mullionId);
                }

                untouchedPanelIds = untouchedPanelIds
                    .Distinct()
                    .Where(id => !selectedLowerOrUpper.Contains(id))
                    .ToList();
                untouchedMullionIds = untouchedMullionIds
                    .Distinct()
                    .Where(id => !selectedMullions.Contains(id))
                    .ToList();
            }

            result.Add(new LinePlan(
                line.Id,
                line.ExistingSegments.Length,
                wholeLine,
                chosen.Select(selection => new SegmentPlan(
                    selection.Geometry,
                    selection.LowerPanelId,
                    selection.UpperPanelId,
                    selection.MullionIds,
                    selection.Direction)).ToList(),
                untouchedPanelIds,
                untouchedMullionIds));
        }

        var selectedPanelIds = new HashSet<long>();
        var selectedMullionIds = new HashSet<long>();
        foreach (var line in result)
        {
            foreach (var segment in line.Segments)
            {
                selectedPanelIds.Add(segment.LowerPanelId);
                selectedPanelIds.Add(segment.UpperPanelId);
                foreach (var mullionId in segment.MullionIds) selectedMullionIds.Add(mullionId);
            }
        }

        return result
            .Select(line => line with
            {
                UntouchedPanelIds = line.UntouchedPanelIds
                    .Where(id => !selectedPanelIds.Contains(id))
                    .ToList(),
                UntouchedMullionIds = line.UntouchedMullionIds
                    .Where(id => !selectedMullionIds.Contains(id))
                    .ToList()
            })
            .ToList();
    }

    private void CollectSegmentSelections(
        long wallId,
        string wallTypeName,
        BoxSnapshot wallBox,
        IReadOnlyList<LineInfo> lines,
        IReadOnlyList<MullionGeometry> mullions,
        IReadOnlyList<PanelGeometry> panels,
        MergeRule rule,
        IDictionary<(long LineId, int SegmentIndex), SegmentSelection> selections)
    {
        var tolerance = rule.GeometryToleranceMm;
        foreach (var line in lines)
        {
            if (Math.Abs(line.StartZ - line.EndZ) > tolerance) continue;
            if (line.Elevation <= wallBox.MinZ + tolerance || line.Elevation >= wallBox.MaxZ - tolerance) continue;
            if (line.SkippedSegmentCount > 0) continue;
            if (!rule.AllowMultiBay && line.ExistingSegments.Length > 1) continue;

            for (var index = 0; index < line.ExistingSegments.Length; index++)
            {
                var key = (line.Id, index);
                if (selections.ContainsKey(key)) continue;
                var geometry = GeometryFromCurve(line.ExistingSegments[index]);
                var segmentPanels = panels
                    .Where(panel => IsPlanCenterInside(panel.Bounds, geometry, 1.0))
                    .ToList();
                var segmentMullions = mullions
                    .Where(mullion => IsMullionOnSegment(mullion, line.Elevation, geometry, tolerance))
                    .ToList();

                var panelSnapshots = segmentPanels
                    .Select(panel => new PanelSnapshot(panel.Id, panel.TypeName, panel.Bounds.MinZ, panel.Bounds.MaxZ))
                    .ToList();

                var snapshot = new CurtainWallSnapshot(
                    wallId,
                    wallTypeName,
                    wallBox.MinZ,
                    wallBox.MaxZ,
                    panelSnapshots,
                    [new GridLineSnapshot(line.Id, line.StartZ, line.EndZ, line.Elevation, 1, 0)],
                    segmentMullions
                        .Select(mullion => new MullionSnapshot(
                            mullion.Id,
                            mullion.TypeName,
                            mullion.StartZ,
                            mullion.EndZ,
                            MullionLength(mullion)))
                        .ToList());

                var decision = _evaluator.Evaluate(snapshot, rule, tolerance);
                if (decision.Candidate is null) continue;
                if (decision.Candidate.LowerPanelIds.Count != 1 || decision.Candidate.UpperPanelIds.Count != 1) continue;
                selections[key] = new SegmentSelection(
                    line.Id,
                    index,
                    geometry,
                    decision.Candidate.LowerPanelIds[0],
                    decision.Candidate.UpperPanelIds[0],
                    decision.Candidate.MullionIds,
                    decision.Candidate.Direction);
            }
        }
    }

    private static SegmentGeometry GeometryFromCurve(Curve curve)
    {
        var start = curve.GetEndPoint(0);
        var end = curve.GetEndPoint(1);
        return new SegmentGeometry(
            Mm(start.X),
            Mm(start.Y),
            Mm(end.X),
            Mm(end.Y));
    }

    private static bool IsPlanCenterInside(BoxSnapshot bounds, SegmentGeometry segment, double toleranceMm)
    {
        var centerX = (bounds.MinX + bounds.MaxX) / 2;
        var centerY = (bounds.MinY + bounds.MaxY) / 2;
        var dx = segment.EndX - segment.StartX;
        var dy = segment.EndY - segment.StartY;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared < 1e-9)
            return Math.Abs(centerX - segment.StartX) <= toleranceMm
                && Math.Abs(centerY - segment.StartY) <= toleranceMm;

        // Panels of a curtain wall are walls with thickness: their XY centre may be shifted
        // perpendicular to the grid line, so only the longitudinal projection defines the bay.
        var projection = (centerX - segment.StartX) * dx + (centerY - segment.StartY) * dy;
        var tolerance = toleranceMm * Math.Sqrt(lengthSquared);
        return projection >= -tolerance && projection <= lengthSquared + tolerance;
    }

    private static bool IsMullionOnSegment(
        MullionGeometry mullion,
        double elevation,
        SegmentGeometry segment,
        double toleranceMm)
    {
        if (Math.Abs(mullion.StartZ - elevation) > toleranceMm
            || Math.Abs(mullion.EndZ - elevation) > toleranceMm)
        {
            return false;
        }

        var dx = segment.EndX - segment.StartX;
        var dy = segment.EndY - segment.StartY;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared < 1e-9)
        {
            return Math.Abs(mullion.StartX - segment.StartX) <= toleranceMm
                && Math.Abs(mullion.StartY - segment.StartY) <= toleranceMm;
        }

        var startProjection = (mullion.StartX - segment.StartX) * dx + (mullion.StartY - segment.StartY) * dy;
        var endProjection = (mullion.EndX - segment.StartX) * dx + (mullion.EndY - segment.StartY) * dy;
        var tolerance = toleranceMm * Math.Sqrt(lengthSquared);
        return Math.Max(startProjection, endProjection) >= -tolerance
            && Math.Min(startProjection, endProjection) <= lengthSquared + tolerance;
    }

    private static double MullionLength(MullionGeometry mullion)
    {
        var dx = mullion.EndX - mullion.StartX;
        var dy = mullion.EndY - mullion.StartY;
        var dz = mullion.EndZ - mullion.StartZ;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static CurtainWallSnapshot WithPanels(CurtainWallSnapshot snapshot, IReadOnlyList<PanelGeometry> panels)
    {
        var panelSnapshots = panels
            .Select(panel => new PanelSnapshot(panel.Id, panel.TypeName, panel.Bounds.MinZ, panel.Bounds.MaxZ))
            .OrderBy(panel => panel.Id)
            .ToList();
        return snapshot with { Panels = panelSnapshots };
    }

    private static CurtainWallSnapshot BuildNonPanelSnapshot(
        Document document,
        Wall wall,
        CurtainGrid grid,
        BoxSnapshot wallBox,
        string wallTypeName,
        Func<Element, string> readTypeName)
    {
        var gridLines = new List<GridLineSnapshot>();
        foreach (var gridLineId in grid.GetUGridLineIds())
        {
            if (document.GetElement(gridLineId) is not CurtainGridLine gridLine) continue;
            var curve = gridLine.FullCurve;
            var startZ = Mm(curve.GetEndPoint(0).Z);
            var endZ = Mm(curve.GetEndPoint(1).Z);
            gridLines.Add(new GridLineSnapshot(
                ElementIdCompat.ToLong(gridLineId),
                startZ,
                endZ,
                (startZ + endZ) / 2,
                gridLine.ExistingSegmentCurves.Size,
                gridLine.SkippedSegmentCurves.Size));
        }

        var mullions = new List<MullionSnapshot>();
        foreach (var mullionId in grid.GetMullionIds())
        {
            if (document.GetElement(mullionId) is not Mullion mullion) continue;
            var curve = mullion.LocationCurve;
            if (curve is null) continue;
            mullions.Add(new MullionSnapshot(
                ElementIdCompat.ToLong(mullionId),
                readTypeName(mullion),
                Mm(curve.GetEndPoint(0).Z),
                Mm(curve.GetEndPoint(1).Z),
                Mm(curve.Length)));
        }

        return new CurtainWallSnapshot(
            ElementIdCompat.ToLong(wall.Id),
            wallTypeName,
            wallBox.MinZ,
            wallBox.MaxZ,
            Array.Empty<PanelSnapshot>(),
            gridLines,
            mullions);
    }

    private string? TryPrepareWorksets(Document document, MergePlan plan)
    {
        if (!document.IsWorkshared || document.IsDetached) return null;

        var elements = new List<Element>();
        var ids = new List<long> { plan.WallId };
        ids.AddRange(plan.GridLineIds);
        ids.AddRange(plan.LowerPanelIds);
        ids.AddRange(plan.UpperPanelIds);
        ids.AddRange(plan.MullionIds);
        foreach (var id in ids)
        {
            if (!ElementIdCompat.TryCreate(id, out var elementId) || elementId is null) continue;
            var element = document.GetElement(elementId);
            if (element is not null) elements.Add(element);
        }

        var worksetsToCheckout = new HashSet<WorksetId>();
        var worksetTable = document.GetWorksetTable();
        foreach (var element in elements)
        {
            var worksetId = ReadWorksetId(element);
            if (worksetId == WorksetId.InvalidWorksetId) continue;
            try
            {
                var workset = worksetTable.GetWorkset(worksetId);
                if (workset is not null && !workset.IsEditable) worksetsToCheckout.Add(worksetId);
            }
            catch (Exception)
            {
                // The editability check below reports the concrete problem.
            }
        }

        if (worksetsToCheckout.Count > 0)
        {
            try
            {
                WorksharingUtils.CheckoutWorksets(document, worksetsToCheckout.ToList());
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "MullionMerge: не удалось выкупить рабочий набор.");
                return "Недоступный рабочий набор: " + exception.Message;
            }
        }

        foreach (var element in elements)
        {
            if (!IsWorksetEditable(document, element))
                return "Рабочий набор витража недоступен для редактирования.";
        }

        return null;
    }

    private bool TryApplyBulk(
        Document document,
        IReadOnlyList<MergePlan> plans,
        IDictionary<long, MergeReportRow> rows,
        Action<string, int, int>? progress,
        double toleranceMm)
    {
        using var transaction = new Transaction(document, MergeDefaults.TransactionName);
        try
        {
            progress?.Invoke("Подготовка изменений…", 0, plans.Count);
            var states = new List<PlanState>(plans.Count);
            foreach (var plan in plans) states.Add(new PlanState(plan, CaptureBefore(document, plan)));

            transaction.Start();
            var bulkFailures = new CurtainWallFailurePreprocessor();
            var options = transaction.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(bulkFailures);
            options.SetDelayedMiniWarnings(false);
            options.SetForcedModalHandling(false);
            options.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(options);

            progress?.Invoke("Удаление импостов и объединение панелей…", 1, plans.Count);
            var wholeLineIds = new List<ElementId>();
            var partialLines = new List<LinePlan>();
            foreach (var state in states)
            {
                foreach (var line in state.Plan.Lines)
                {
                    if (!line.RemoveWholeLine)
                    {
                        partialLines.Add(line);
                        continue;
                    }

                    if (!ElementIdCompat.TryCreate(line.GridLineId, out var lineId) || lineId is null)
                        throw new InvalidOperationException("Некорректный ID линии сетки.");
                    wholeLineIds.Add(lineId);
                }
            }

            var typesChanged = false;
            foreach (var state in states)
            {
                if (ApplyDirectionalTypeChanges(document, state.Before)) typesChanged = true;
            }
            if (typesChanged) document.Regenerate();
            if (wholeLineIds.Count > 0) document.Delete(wholeLineIds);
            foreach (var line in partialLines) RemovePartialLine(document, line);
            document.Regenerate();

            progress?.Invoke("Проверка результата…", plans.Count, plans.Count);
            var messages = new List<string>(states.Count);
            var validationErrors = new List<string>();
            foreach (var state in states)
            {
                try
                {
                    messages.Add(ValidateAfter(document, state.Plan, state.Before, toleranceMm));
                }
                catch (Exception exception)
                {
                    validationErrors.Add(state.Plan.WallId + ": " + exception.Message);
                }
            }
            if (validationErrors.Count > 0)
            {
                _logger.LogWarning(
                    "MullionMerge: пакетная проверка не прошла для {Count} витражей: {Details}",
                    validationErrors.Count,
                    string.Join(" | ", validationErrors.Take(30)));
                try
                {
                    if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
                }
                catch (Exception)
                {
                    // Transaction may already be closed by Revit.
                }
                return false;
            }

            progress?.Invoke("Фиксация изменений…", plans.Count, plans.Count);
            var status = transaction.Commit();
            if (status != TransactionStatus.Committed)
            {
                _logger.LogWarning(
                    "MullionMerge: пакетная фиксация не выполнена, статус {Status}. {Detail}",
                    status,
                    bulkFailures.Errors.Count == 0 ? "Ошибок Revit нет." : string.Join(" | ", bulkFailures.Errors));
                try
                {
                    if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
                }
                catch (Exception)
                {
                    // Transaction may already be closed by Revit.
                }
                return false;
            }

            for (var index = 0; index < states.Count; index++)
            {
                var plan = states[index].Plan;
                rows[plan.WallId] = new MergeReportRow(
                    plan.WallId,
                    plan.WallTypeName,
                    MergeStatus.Applied,
                    messages[index],
                    plan.PreservedPanelIds);
            }

            _logger.LogInformation("MullionMerge: пакетное удаление и проверка прошли для {Count} витражей.", plans.Count);
            return true;
        }
        catch (Exception exception)
        {
            try
            {
                if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
            }
            catch (Exception)
            {
                // Transaction may already be closed by Revit.
            }

            _logger.LogWarning(exception, "MullionMerge: пакетная попытка не прошла — будет выполнена по-витражная обработка.");
            return false;
        }
    }

    private static PlanBefore CaptureBefore(Document document, MergePlan plan)
    {
        if (!ElementIdCompat.TryCreate(plan.WallId, out var wallId) || wallId is null)
            throw new InvalidOperationException("Некорректный ID витража.");
        if (document.GetElement(wallId) is not Wall wall)
            throw new InvalidOperationException("Витраж не найден.");
        if (wall.CurtainGrid is null)
            throw new InvalidOperationException("У витража пропала сетка.");

        var wallBoxBefore = wall.get_BoundingBox(null)
                            ?? throw new InvalidOperationException("У витража нет габаритов.");
        var linesBefore = new List<LineBefore>();
        var segmentsBefore = new List<SegmentBefore>();
        var untouchedPanels = new Dictionary<long, PanelBefore>();
        var untouchedMullions = new Dictionary<long, PanelBefore>();

        foreach (var line in plan.Lines)
        {
            if (!ElementIdCompat.TryCreate(line.GridLineId, out var lineId) || lineId is null)
                throw new InvalidOperationException("Некорректный ID линии сетки.");
            if (document.GetElement(lineId) is not CurtainGridLine)
                throw new InvalidOperationException("Линия сетки не найдена.");
            linesBefore.Add(new LineBefore(
                line.GridLineId,
                line.ExistingSegmentCount,
                line.RemoveWholeLine,
                line.Segments.Count));

            foreach (var segment in line.Segments)
            {
                var lower = Resolve(document, segment.LowerPanelId, "Нижняя панель");
                var lowerBox = lower.get_BoundingBox(null)
                               ?? throw new InvalidOperationException("У нижней панели нет габаритов.");
                var upper = Resolve(document, segment.UpperPanelId, "Верхняя панель");
                var upperBox = upper.get_BoundingBox(null)
                               ?? throw new InvalidOperationException("У верхней панели нет габаритов.");
                foreach (var mullionId in segment.MullionIds)
                {
                    if (!ElementIdCompat.TryCreate(mullionId, out var elementId) || elementId is null
                        || document.GetElement(elementId) is null)
                    {
                        throw new InvalidOperationException("Импост не найден.");
                    }
                }

                segmentsBefore.Add(new SegmentBefore(
                    segment.LowerPanelId,
                    ToBox(lowerBox),
                    ElementIdCompat.ToLong(lower.GetTypeId()),
                    segment.UpperPanelId,
                    ToBox(upperBox),
                    ElementIdCompat.ToLong(upper.GetTypeId()),
                    segment.MullionIds,
                    segment.Direction));
            }

            foreach (var untouchedId in line.UntouchedPanelIds)
            {
                if (!untouchedPanels.ContainsKey(untouchedId)) CaptureUnchanged(document, untouchedId, "панель", untouchedPanels);
            }
            foreach (var untouchedId in line.UntouchedMullionIds)
            {
                if (!untouchedMullions.ContainsKey(untouchedId)) CaptureUnchanged(document, untouchedId, "импост", untouchedMullions);
            }
        }

        return new PlanBefore(
            ToBox(wallBoxBefore),
            LocationSnapshot.From(wall),
            segmentsBefore,
            linesBefore,
            untouchedPanels,
            untouchedMullions);
    }

    private static void CaptureUnchanged(
        Document document,
        long id,
        string label,
        IDictionary<long, PanelBefore> target)
    {
        var element = Resolve(document, id, "Соседняя " + label);
        var box = element.get_BoundingBox(null)
                  ?? throw new InvalidOperationException("У соседнего элемента нет габаритов.");
        target[id] = new PanelBefore(
            ToBox(box),
            ElementIdCompat.ToLong(element.GetTypeId()),
            id);
    }

    private static IReadOnlyList<PanelChain> BuildPanelChains(IReadOnlyList<SegmentBefore> segments)
    {
        var parent = new Dictionary<long, long>();
        var panels = new Dictionary<long, (BoxSnapshot Bounds, long TypeId)>();

        void Add(long id, BoxSnapshot bounds, long typeId)
        {
            if (!parent.ContainsKey(id)) parent[id] = id;
            if (!panels.ContainsKey(id)) panels[id] = (bounds, typeId);
        }

        long Find(long id)
        {
            var root = id;
            while (parent[root] != root) root = parent[root];
            while (parent[id] != id)
            {
                var next = parent[id];
                parent[id] = root;
                id = next;
            }
            return root;
        }

        void Union(long first, long second)
        {
            var firstRoot = Find(first);
            var secondRoot = Find(second);
            if (firstRoot != secondRoot) parent[secondRoot] = firstRoot;
        }

        foreach (var segment in segments)
        {
            Add(segment.LowerPanelId, segment.LowerBounds, segment.LowerTypeId);
            Add(segment.UpperPanelId, segment.UpperBounds, segment.UpperTypeId);
            Union(segment.LowerPanelId, segment.UpperPanelId);
        }

        var chains = new List<PanelChain>();
        var allIds = parent.Keys.ToList();
        foreach (var group in allIds.GroupBy(Find))
        {
            var ids = group.OrderBy(id => id).ToHashSet();
            var groupSegments = segments
                .Where(segment => ids.Contains(segment.LowerPanelId) && ids.Contains(segment.UpperPanelId))
                .ToList();
            var bottomId = group.OrderBy(id => panels[id].Bounds.MinZ).ThenBy(id => id).First();
            var bottomSegment = groupSegments.FirstOrDefault(segment => segment.LowerPanelId == bottomId);
            var desiredTypeId = bottomSegment is null
                ? panels[bottomId].TypeId
                : bottomSegment.Direction == MergeDirection.Up
                    ? bottomSegment.LowerTypeId
                    : bottomSegment.UpperTypeId;

            chains.Add(new PanelChain(
                bottomId,
                panels[bottomId].TypeId,
                desiredTypeId,
                group.Min(id => panels[id].Bounds.MinZ),
                group.Max(id => panels[id].Bounds.MaxZ),
                ids.Where(id => id != bottomId).OrderBy(id => id).ToList(),
                groupSegments.SelectMany(segment => segment.MullionIds).Distinct().ToList()));
        }

        return chains;
    }

    private static bool ApplyDirectionalTypeChanges(Document document, PlanBefore before)
    {
        var changed = false;
        foreach (var chain in BuildPanelChains(before.Segments))
        {
            if (!ElementIdCompat.TryCreate(chain.BottomPanelId, out var bottomId) || bottomId is null)
                throw new InvalidOperationException("Некорректный ID сохраняемой панели.");
            var bottom = document.GetElement(bottomId)
                         ?? throw new InvalidOperationException("Сохраняемая панель не найдена после удаления линии.");
            if (ElementIdCompat.ToLong(bottom.GetTypeId()) == chain.DesiredTypeId) continue;
            if (!ElementIdCompat.TryCreate(chain.DesiredTypeId, out var desiredTypeId) || desiredTypeId is null)
                throw new InvalidOperationException("Некорректный ID типа остекления.");
            bottom.ChangeTypeId(desiredTypeId);
            changed = true;
        }
        return changed;
    }

    private static string ValidateAfter(Document document, MergePlan plan, PlanBefore before, double toleranceMm)
    {
        var tolerance = toleranceMm;
        if (!ElementIdCompat.TryCreate(plan.WallId, out var wallId) || wallId is null)
            throw new InvalidOperationException("Некорректный ID витража.");
        var wallAfter = document.GetElement(wallId) as Wall
                        ?? throw new InvalidOperationException("Витраж исчез после удаления линии сетки.");
        var wallBoxAfter = wallAfter.get_BoundingBox(null)
                           ?? throw new InvalidOperationException("У витража пропали габариты.");
        if (!before.WallBounds.IsNear(ToBox(wallBoxAfter), tolerance))
            throw new InvalidOperationException("Габариты витража изменились — изменение отменено.");
        if (!before.Location.IsNear(LocationSnapshot.From(wallAfter), tolerance))
            throw new InvalidOperationException("Положение витража изменилось — изменение отменено.");

        foreach (var line in before.Lines)
        {
            if (!ElementIdCompat.TryCreate(line.GridLineId, out var lineId) || lineId is null)
                throw new InvalidOperationException("Некорректный ID линии сетки.");
            var lineElement = document.GetElement(lineId);
            if (line.RemoveWholeLine)
            {
                if (lineElement is not null) throw new InvalidOperationException("Линия сетки не удалена.");
                continue;
            }

            if (lineElement is not CurtainGridLine lineAfter)
                throw new InvalidOperationException("Линия сетки исчезла.");
            var remainingSegments = Curves(lineAfter.ExistingSegmentCurves).Length;
            if (remainingSegments != line.OriginalSegmentCount - line.SelectedSegmentCount)
                throw new InvalidOperationException("Число оставшихся сегментов линии сетки не совпало с расчётом.");
        }

        foreach (var chain in BuildPanelChains(before.Segments))
        {
            var after = Resolve(document, chain.BottomPanelId, "Сохранённая панель");
            if (ElementIdCompat.ToLong(after.GetTypeId()) != chain.DesiredTypeId)
                throw new InvalidOperationException("У сохранённой панели изменился тип.");
            var box = after.get_BoundingBox(null)
                      ?? throw new InvalidOperationException("У сохранённой панели пропали габариты.");
            var afterBounds = ToBox(box);
            if (Math.Abs(afterBounds.MinZ - chain.MinZ) > tolerance)
                throw new InvalidOperationException("Нижняя граница панели сместилась.");
            if (afterBounds.MaxZ < chain.MaxZ - tolerance)
                throw new InvalidOperationException("Существующая панель не заполнила весь проём.");

            foreach (var removedId in chain.RemovedPanelIds)
            {
                if (ElementIdCompat.TryCreate(removedId, out var removedElementId) && removedElementId is not null
                    && document.GetElement(removedElementId) is not null)
                {
                    throw new InvalidOperationException("Удаляемая панель не удалена (ID " + removedId + ").");
                }
            }

            foreach (var mullionId in chain.MullionIds)
            {
                if (ElementIdCompat.TryCreate(mullionId, out var id) && id is not null && document.GetElement(id) is not null)
                    throw new InvalidOperationException("Импост не удалён (ID " + mullionId + ").");
            }
        }

        foreach (var pair in before.UntouchedPanels)
        {
            var after = Resolve(document, pair.Key, "Соседняя панель");
            if (ElementIdCompat.ToLong(after.GetTypeId()) != pair.Value.TypeId)
                throw new InvalidOperationException("У соседней панели изменился тип.");
            var box = after.get_BoundingBox(null)
                      ?? throw new InvalidOperationException("У соседней панели пропали габариты.");
            var afterBounds = ToBox(box);
            if (Math.Abs(afterBounds.MinZ - pair.Value.Bounds.MinZ) > tolerance
                || Math.Abs(afterBounds.MaxZ - pair.Value.Bounds.MaxZ) > tolerance)
                throw new InvalidOperationException(
                    "Затронута соседняя часть витража (изменилась высота панели " + pair.Key + ").");
        }

        foreach (var pair in before.UntouchedMullions)
        {
            var after = Resolve(document, pair.Key, "Соседний импост");
            if (ElementIdCompat.ToLong(after.GetTypeId()) != pair.Value.TypeId)
                throw new InvalidOperationException("У соседнего импоста изменился тип.");
            var box = after.get_BoundingBox(null)
                      ?? throw new InvalidOperationException("У соседнего импоста пропали габариты.");
            if (!pair.Value.Bounds.IsNear(ToBox(box), tolerance))
                throw new InvalidOperationException("Затронут соседний импост (ID " + pair.Key + ").");
        }

        var hasRetypedPanel = BuildPanelChains(before.Segments)
            .Any(chain => chain.BottomOriginalTypeId != chain.DesiredTypeId);
        return hasRetypedPanel
            ? "Импост удалён; панель " + string.Join(", ", plan.PreservedPanelIds)
                + " переведена в тип остекления и расширена на весь проём."
            : "Импост удалён; существующая панель " + string.Join(", ", plan.PreservedPanelIds)
                + " расширена на весь проём.";
    }

    private static string ExecutePlan(Document document, MergePlan plan, double toleranceMm)
    {
        var before = CaptureBefore(document, plan);
        if (ApplyDirectionalTypeChanges(document, before)) document.Regenerate();
        var wholeLineIds = new List<ElementId>();
        foreach (var line in plan.Lines)
        {
            if (!line.RemoveWholeLine) continue;
            if (!ElementIdCompat.TryCreate(line.GridLineId, out var lineId) || lineId is null)
                throw new InvalidOperationException("Некорректный ID линии сетки.");
            wholeLineIds.Add(lineId);
        }

        if (wholeLineIds.Count > 0) document.Delete(wholeLineIds);
        foreach (var line in plan.Lines)
        {
            if (!line.RemoveWholeLine) RemovePartialLine(document, line);
        }
        document.Regenerate();
        return ValidateAfter(document, plan, before, toleranceMm);
    }

    private static void RemovePartialLine(Document document, LinePlan line)
    {
        var mullionIds = new HashSet<long>();
        foreach (var segment in line.Segments)
        {
            if (!ElementIdCompat.TryCreate(line.GridLineId, out var lineId) || lineId is null)
                throw new InvalidOperationException("Некорректный ID линии сетки.");
            if (document.GetElement(lineId) is not CurtainGridLine gridLine)
                throw new InvalidOperationException("Линия сетки не найдена.");
            var segmentCurve = Curves(gridLine.ExistingSegmentCurves)
                .FirstOrDefault(curve => SegmentMatches(curve, segment.Geometry));
            if (segmentCurve is null)
                throw new InvalidOperationException("Сегмент линии сетки не найден.");

            gridLine.RemoveSegment(segmentCurve);
            foreach (var mullionId in segment.MullionIds) mullionIds.Add(mullionId);
        }

        foreach (var mullionId in mullionIds)
        {
            if (!ElementIdCompat.TryCreate(mullionId, out var id) || id is null) continue;
            if (document.GetElement(id) is not null) document.Delete(id);
        }
    }

    private static bool SegmentMatches(Curve curve, SegmentGeometry geometry)
    {
        const double toleranceMm = 0.1;
        var start = curve.GetEndPoint(0);
        var end = curve.GetEndPoint(1);
        var startX = Mm(start.X);
        var startY = Mm(start.Y);
        var endX = Mm(end.X);
        var endY = Mm(end.Y);
        return (Math.Abs(startX - geometry.StartX) <= toleranceMm
                && Math.Abs(startY - geometry.StartY) <= toleranceMm
                && Math.Abs(endX - geometry.EndX) <= toleranceMm
                && Math.Abs(endY - geometry.EndY) <= toleranceMm)
            || (Math.Abs(startX - geometry.EndX) <= toleranceMm
                && Math.Abs(startY - geometry.EndY) <= toleranceMm
                && Math.Abs(endX - geometry.StartX) <= toleranceMm
                && Math.Abs(endY - geometry.StartY) <= toleranceMm);
    }

    private static Element Resolve(Document document, long id, string label)
    {
        if (!ElementIdCompat.TryCreate(id, out var elementId) || elementId is null)
            throw new InvalidOperationException(label + " не найдена (ID " + id + ").");
        return document.GetElement(elementId)
               ?? throw new InvalidOperationException(label + " не найдена (ID " + id + ").");
    }

    private static IReadOnlyList<MergeReportRow> OrderedRows(
        IReadOnlyList<Wall> walls,
        IReadOnlyDictionary<long, MergeReportRow> rows)
    {
        var ordered = new List<MergeReportRow>(walls.Count);
        foreach (var wall in walls)
        {
            var wallId = ElementIdCompat.ToLong(wall.Id);
            if (rows.TryGetValue(wallId, out var row)) ordered.Add(row);
        }
        return ordered;
    }

    private static MergeReportRow Skipped(long wallId, string wallTypeName, string reason)
        => new(wallId, wallTypeName ?? string.Empty, MergeStatus.Skipped, reason, Array.Empty<long>());

    private static void MarkAppliedAsErrors(
        IDictionary<long, MergeReportRow> rows,
        IReadOnlyList<MergePlan> plans,
        string message)
    {
        foreach (var plan in plans)
        {
            if (rows.TryGetValue(plan.WallId, out var existing) && existing.Status != MergeStatus.Applied) continue;
            rows[plan.WallId] = new MergeReportRow(
                plan.WallId,
                plan.WallTypeName,
                MergeStatus.Error,
                message,
                Array.Empty<long>());
        }
    }

    private static bool IsContained(BoxSnapshot inner, BoxSnapshot outer, double toleranceMm)
        => inner.MinX >= outer.MinX - toleranceMm
           && inner.MaxX <= outer.MaxX + toleranceMm
           && inner.MinY >= outer.MinY - toleranceMm
           && inner.MaxY <= outer.MaxY + toleranceMm
           && inner.MinZ >= outer.MinZ - toleranceMm
           && inner.MaxZ <= outer.MaxZ + toleranceMm;

    private static bool HasCenterInside(BoxSnapshot inner, BoxSnapshot outer)
    {
        var x = (inner.MinX + inner.MaxX) / 2;
        var y = (inner.MinY + inner.MaxY) / 2;
        var z = (inner.MinZ + inner.MaxZ) / 2;
        return x >= outer.MinX && x <= outer.MaxX
            && y >= outer.MinY && y <= outer.MaxY
            && z >= outer.MinZ && z <= outer.MaxZ;
    }

    private static BoxSnapshot ToBox(BoundingBoxXYZ box) => new(
        Mm(box.Min.X),
        Mm(box.Min.Y),
        Mm(box.Min.Z),
        Mm(box.Max.X),
        Mm(box.Max.Y),
        Mm(box.Max.Z));

    private static Curve[] Curves(CurveArray array)
    {
        var result = new Curve[array.Size];
        for (var index = 0; index < array.Size; index++) result[index] = (Curve)array.get_Item(index);
        return result;
    }

    private static double Mm(double feet) => feet * MmPerFoot;

    private static WorksetId ReadWorksetId(Element element)
    {
        try
        {
            return element.WorksetId ?? WorksetId.InvalidWorksetId;
        }
        catch (Exception)
        {
            return WorksetId.InvalidWorksetId;
        }
    }

    private static bool IsWorksetEditable(Document document, Element element)
    {
        if (!document.IsWorkshared || document.IsDetached) return true;
        var worksetId = ReadWorksetId(element);
        if (worksetId == WorksetId.InvalidWorksetId) return true;
        try
        {
            var workset = document.GetWorksetTable().GetWorkset(worksetId);
            return workset is null || workset.IsEditable;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private sealed record PanelGeometry(long Id, string TypeName, BoxSnapshot Bounds);

    private sealed record LineInfo(
        long Id,
        double StartZ,
        double EndZ,
        double Elevation,
        Curve[] ExistingSegments,
        int SkippedSegmentCount);

    private sealed record MullionGeometry(
        long Id,
        string TypeName,
        double StartX,
        double StartY,
        double StartZ,
        double EndX,
        double EndY,
        double EndZ);

    private sealed record SegmentGeometry(double StartX, double StartY, double EndX, double EndY);

    private sealed record SegmentSelection(
        long LineId,
        int SegmentIndex,
        SegmentGeometry Geometry,
        long LowerPanelId,
        long UpperPanelId,
        IReadOnlyList<long> MullionIds,
        MergeDirection Direction);

    private sealed record SegmentPlan(
        SegmentGeometry Geometry,
        long LowerPanelId,
        long UpperPanelId,
        IReadOnlyList<long> MullionIds,
        MergeDirection Direction);

    private sealed record LinePlan(
        long GridLineId,
        int ExistingSegmentCount,
        bool RemoveWholeLine,
        IReadOnlyList<SegmentPlan> Segments,
        IReadOnlyList<long> UntouchedPanelIds,
        IReadOnlyList<long> UntouchedMullionIds);

    private sealed record MergePlan(
        long WallId,
        string WallTypeName,
        IReadOnlyList<LinePlan> Lines)
    {
        public IReadOnlyList<long> GridLineIds => Lines.Select(line => line.GridLineId).ToArray();

        public IReadOnlyList<long> LowerPanelIds => Lines.SelectMany(line => line.Segments)
            .Select(segment => segment.LowerPanelId)
            .ToArray();

        public IReadOnlyList<long> UpperPanelIds => Lines.SelectMany(line => line.Segments)
            .Select(segment => segment.UpperPanelId)
            .ToArray();

        public IReadOnlyList<long> PreservedPanelIds => Lines.SelectMany(line => line.Segments)
            .Select(segment => segment.LowerPanelId)
            .Where(id => Lines.SelectMany(line => line.Segments).All(segment => segment.UpperPanelId != id))
            .Distinct()
            .ToArray();

        public IReadOnlyList<long> MullionIds => Lines.SelectMany(line => line.Segments)
            .SelectMany(segment => segment.MullionIds)
            .Distinct()
            .ToArray();
    }

    private sealed record PlanState(MergePlan Plan, PlanBefore Before);

    private sealed record SegmentBefore(
        long LowerPanelId,
        BoxSnapshot LowerBounds,
        long LowerTypeId,
        long UpperPanelId,
        BoxSnapshot UpperBounds,
        long UpperTypeId,
        IReadOnlyList<long> MullionIds,
        MergeDirection Direction);

    private sealed record LineBefore(
        long GridLineId,
        int OriginalSegmentCount,
        bool RemoveWholeLine,
        int SelectedSegmentCount);

    private sealed record PlanBefore(
        BoxSnapshot WallBounds,
        LocationSnapshot Location,
        IReadOnlyList<SegmentBefore> Segments,
        IReadOnlyList<LineBefore> Lines,
        IReadOnlyDictionary<long, PanelBefore> UntouchedPanels,
        IReadOnlyDictionary<long, PanelBefore> UntouchedMullions);

    private sealed record PanelBefore(BoxSnapshot Bounds, long TypeId, long ElementId);

    private sealed record PanelChain(
        long BottomPanelId,
        long BottomOriginalTypeId,
        long DesiredTypeId,
        double MinZ,
        double MaxZ,
        IReadOnlyList<long> RemovedPanelIds,
        IReadOnlyList<long> MullionIds);

    private sealed record LocationSnapshot(
        bool HasCurve,
        double X0,
        double Y0,
        double Z0,
        double X1,
        double Y1,
        double Z1)
    {
        public static LocationSnapshot From(Wall wall)
        {
            if (wall.Location is LocationCurve { Curve: not null } location)
            {
                var point0 = location.Curve.GetEndPoint(0);
                var point1 = location.Curve.GetEndPoint(1);
                return new LocationSnapshot(
                    true,
                    Mm(point0.X),
                    Mm(point0.Y),
                    Mm(point0.Z),
                    Mm(point1.X),
                    Mm(point1.Y),
                    Mm(point1.Z));
            }

            return new LocationSnapshot(false, 0, 0, 0, 0, 0, 0);
        }

        public bool IsNear(LocationSnapshot other, double toleranceMm)
        {
            if (!HasCurve || !other.HasCurve) return true;
            return Distance(X0, Y0, Z0, other.X0, other.Y0, other.Z0) <= toleranceMm
                && Distance(X1, Y1, Z1, other.X1, other.Y1, other.Z1) <= toleranceMm;
        }

        private static double Distance(double x0, double y0, double z0, double x1, double y1, double z1)
        {
            var dx = x1 - x0;
            var dy = y1 - y0;
            var dz = z1 - z0;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
