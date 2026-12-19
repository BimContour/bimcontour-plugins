using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartContour.Core;
using BimContour.Revit.SmartContour.Core.Dimensions;
using BimContour.Revit.SmartContour.Core.Geometry;
using BimContour.Revit.SmartContour.Core.Results;
using BimContour.Revit.SmartContour.Core.Settings;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartContour.Services;

/// <summary>
///     Builds dimension chains for the union contour of the selected floors and creates the Revit
///     dimensions. The core planner owns the chain geometry; this service owns the reference lookup,
///     the duplicate filtering and the single creation transaction.
/// </summary>
public sealed class DimensionChainService
{
    private readonly FloorContourReader _reader;
    private readonly DimensionReferenceCollector _referenceCollector;
    private readonly ILogger<DimensionChainService> _logger;

    public DimensionChainService(
        FloorContourReader reader,
        DimensionReferenceCollector referenceCollector,
        ILogger<DimensionChainService> logger)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _referenceCollector = referenceCollector ?? throw new ArgumentNullException(nameof(referenceCollector));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Builds the chains and creates the dimensions on the active plan.</summary>
    public DimensionChainRunResult Build(
        UIApplication uiApplication,
        DimensionChainOptions options,
        Action<ProgressReport>? progress = null)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var read = _reader.Read(uiApplication, new UnionContourOptions { IncludeHoles = true, CreateLines = false }, progress);
        if (!read.Union.HasContour)
            return DimensionChainRunResult.Empty(DimensionChainText.NoChains);

        var references = _referenceCollector.Collect(read.View.Document, read.Floors, read.View);
        var axes = options.UseAxisAnchors
            ? references.Axes.Select(axis => axis.Segment).ToList()
            : new List<PlanSegment>();

        var plans = new List<DimensionChainPlan>();
        foreach (var walk in read.Union.Walks)
        {
            if (walk.IsHole) continue;

            var sides = new List<PlanSegment>();
            foreach (var group in walk.Groups)
            {
                foreach (var side in group.Sides)
                    sides.Add(new PlanSegment(side.Start, side.End));
            }

            plans.AddRange(DimensionChainPlanner.Build(sides, axes, options));
        }

        if (plans.Count == 0)
            return DimensionChainRunResult.Empty("Размерные цепочки не построены: контур не дал ни одной стороны.");

        var rows = new List<DimensionChainRow>(plans.Count);
        var created = 0;
        var skipped = 0;
        var zero = options.ZeroSegmentToleranceFeet;
        var document = read.View.Document;

        using var transaction = new Transaction(document, SmartContourConstants.DimensionTransactionName);
        transaction.Start();
        try
        {
            foreach (var plan in plans)
            {
                progress?.Invoke(new ProgressReport(
                    $"Создание размеров: {rows.Count + 1} из {plans.Count}",
                    rows.Count + 1,
                    plans.Count));

                var direction = new PlanPoint(
                    plan.LineEnd.X - plan.LineStart.X,
                    plan.LineEnd.Y - plan.LineStart.Y);
                var outcome = CreateDimension(document, read.View, plan, references, options, zero, direction);
                if (outcome.DimensionId.HasValue) created++;
                else skipped++;

                rows.Add(new DimensionChainRow(
                    rows.Count + 1,
                    plan.SideIndices.Count,
                    plan.Points.Count,
                    SmartContourUnits.FeetToMillimeters(plan.LineStart.DistanceTo(plan.LineEnd)),
                    ContourText.FormatPoint(plan.HighestPoint),
                    DimensionChainText.StatusLabel(outcome.DimensionId.HasValue),
                    DimensionChainText.DimensionId(outcome.DimensionId),
                    outcome.Reason));
            }

            transaction.Commit();
        }
        catch
        {
            transaction.RollBack();
            throw;
        }

        var tickCount = plans.Sum(plan => plan.Points.Count);
        return new DimensionChainRunResult(
            rows,
            DimensionChainText.Summary(plans.Count, created, skipped, tickCount),
            created,
            skipped);
    }

    private DimensionCreationOutcome CreateDimension(
        Document document,
        ViewPlan view,
        DimensionChainPlan plan,
        DimensionReferenceSet references,
        DimensionChainOptions options,
        double zeroTolerance,
        PlanPoint direction)
    {
        var keptPoints = new List<PlanPoint>();
        var keptReferences = new List<Reference>();
        var usedReferences = new HashSet<string>(StringComparer.Ordinal);
        var unresolved = 0;
        var duplicates = 0;

        foreach (var tick in plan.Points)
        {
            var reference = DimensionTickReferenceResolver.Resolve(tick, references, direction, options, out _);
            if (reference is null)
            {
                unresolved++;
                continue;
            }

            if (keptPoints.Count > 0 && keptPoints[keptPoints.Count - 1].DistanceTo(tick.Point) < zeroTolerance)
                continue;

            var key = DimensionTickReferenceResolver.StableKey(reference, document);
            if (!usedReferences.Add(key))
            {
                duplicates++;
                continue;
            }

            keptPoints.Add(tick.Point);
            keptReferences.Add(reference);
        }

        if (keptReferences.Count < 2)
        {
            var reason = unresolved > 0 ? $"привязок меньше двух (без привязки: {unresolved})" : "привязок меньше двух";
            return new DimensionCreationOutcome(null, reason);
        }

        var start = keptPoints[0];
        var end = keptPoints[keptPoints.Count - 1];
        if (start.DistanceTo(end) <= document.Application.ShortCurveTolerance)
            return new DimensionCreationOutcome(null, "линия цепочки вырождена");

        var elevation = view.GenLevel?.Elevation ?? view.Origin.Z;
        var lineStart = new XYZ(start.X, start.Y, elevation);
        var lineEnd = new XYZ(end.X, end.Y, elevation);
        var referenceArray = new ReferenceArray();
        foreach (var reference in keptReferences) referenceArray.Append(reference);

        try
        {
            var dimension = document.Create.NewDimension(view, Line.CreateBound(lineStart, lineEnd), referenceArray);
            if (dimension.NumberOfSegments == 0)
            {
                document.Delete(dimension.Id);
                return new DimensionCreationOutcome(null, "размер вырожден и удалён");
            }

            if (dimension.get_BoundingBox(view) is null)
            {
                document.Delete(dimension.Id);
                return new DimensionCreationOutcome(null, "размер не имеет представления на виде и удалён");
            }

            return new DimensionCreationOutcome(dimension.Id.ToLong(), string.Empty);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "SmartContour: не удалось создать размерную цепочку.");
            return new DimensionCreationOutcome(null, "сбой создания: " + exception.Message);
        }
    }

    private readonly struct DimensionCreationOutcome
    {
        public DimensionCreationOutcome(long? dimensionId, string reason)
        {
            DimensionId = dimensionId;
            Reason = reason;
        }

        public long? DimensionId { get; }

        public string Reason { get; }
    }
}
