using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartContour.Core;
using BimContour.Revit.SmartContour.Core.Crop;
using BimContour.Revit.SmartContour.Core.Geometry;
using BimContour.Revit.SmartContour.Core.Results;
using BimContour.Revit.SmartContour.Core.Settings;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.SmartContour.Services;

/// <summary>
///     Collects the content of the active plan view — visible model elements crossing the cut band and,
///     optionally, room footprints — builds a tight rectilinear contour around it and applies the
///     contour as the view crop region. The geometry algorithm lives in the Core project; this service
///     owns the Revit reads, the view-plane transforms and the transaction.
/// </summary>
public sealed class ViewCropContourService
{
    /// <summary>Category ids that must not pull the crop contour: furniture, entourage and annotation-like model lines.</summary>
    private static readonly HashSet<long> ExcludedCategoryIds =
    [
        (long)(int)BuiltInCategory.OST_Furniture,
        (long)(int)BuiltInCategory.OST_FurnitureSystems,
        (long)(int)BuiltInCategory.OST_Casework,
        (long)(int)BuiltInCategory.OST_Entourage,
        (long)(int)BuiltInCategory.OST_Planting,
        (long)(int)BuiltInCategory.OST_SpecialityEquipment,
        (long)(int)BuiltInCategory.OST_Lines,
        (long)(int)BuiltInCategory.OST_Rooms,
        (long)(int)BuiltInCategory.OST_Areas,
        (long)(int)BuiltInCategory.OST_MEPSpaces
    ];

    /// <summary>
    ///     Builds and applies the crop contour of the active plan view. A view that is not a plan, an
    ///     empty selection in selected-only mode and a degenerate contour are reported as user errors;
    ///     the crop transaction rolls back on any Revit failure.
    /// </summary>
    public ContourRunResult Build(
        UIApplication uiApplication,
        CropContourOptions options,
        Action<ProgressReport>? progress = null)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var uiDocument = uiApplication.ActiveUIDocument
                         ?? throw new InvalidOperationException("Откройте документ, чтобы построить контур обрезки.");
        var document = uiDocument.Document;

        if (document.ActiveView is not ViewPlan view)
            throw new InvalidOperationException("Контур обрезки строится на плане: откройте вид в плане.");

        var collection = Collect(uiDocument, view, options, progress);
        if (collection.Boxes.Count == 0)
            return ContourResultFactory.ForCrop(RectilinearContourResult.Empty, collection.ElementCount, collection.RoomCount);

        progress?.Invoke(new ProgressReport("Построение контура обрезки…", 1, 2));
        var contour = RectilinearContourTracer.Trace(
            collection.Boxes,
            options.PaddingFeet,
            options.MergeToleranceFeet,
            options.MinEdgeFeet);

        if (contour.IsEmpty)
            return ContourResultFactory.ForCrop(contour, collection.ElementCount, collection.RoomCount);

        progress?.Invoke(new ProgressReport("Применение обрезки к виду…", 2, 2));
        Apply(document, view, contour, collection.Transform);

        var worldPoints = contour.Points
            .Select(point => ToWorld(point, collection.Transform))
            .Select(world => new PlanPoint(world.X, world.Y))
            .ToList();
        var worldContour = new RectilinearContourResult(worldPoints, contour.UsedBoundingRectangleFallback);
        return ContourResultFactory.ForCrop(worldContour, collection.ElementCount, collection.RoomCount);
    }

    private static CropCollection Collect(
        UIDocument uiDocument,
        ViewPlan view,
        CropContourOptions options,
        Action<ProgressReport>? progress)
    {
        var document = uiDocument.Document;
        var transform = GetCropTransform(view);
        var cutZ = GetCutPlaneZ(view);
        var bottom = cutZ - SmartContourUnits.MillimetersToFeet(SmartContourDefaults.CropCutBandBelowMillimeters);
        var top = cutZ + SmartContourUnits.MillimetersToFeet(SmartContourDefaults.CropCutBandAboveMillimeters);

        var collection = new CropCollection(transform);
        var localLimit = options.SelectedOnly ? null : GetLocalCropLimit(view);
        if (options.SelectedOnly)
        {
            var selection = uiDocument.Selection.GetElementIds();
            if (selection.Count == 0)
                throw new InvalidOperationException("Режим «Только выделенные» включён, но в модели ничего не выделено.");

            foreach (var id in selection)
            {
                var element = document.GetElement(id);
                if (element is null) continue;

                if (element is Room room)
                {
                    if (options.IncludeRooms && AddRoom(room, transform, bottom, top, collection, localLimit)) collection.RoomCount++;
                    continue;
                }

                if (AddElement(element, view, transform, bottom, top, collection, localLimit)) collection.ElementCount++;
            }

            return collection;
        }

        var elements = document.CollectElements(view.Id).WhereElementIsNotElementType().ToElements();
        var total = elements.Count;
        var done = 0;
        foreach (var element in elements)
        {
            done++;
            if (done % 500 == 0)
                progress?.Invoke(new ProgressReport($"Сбор элементов: {done} из {total}", done, total + 1));

            if (AddElement(element, view, transform, bottom, top, collection, localLimit)) collection.ElementCount++;
        }

        if (!options.IncludeRooms) return collection;

        var rooms = document.CollectElements()
            .OfCategories(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .ToElements()
            .OfType<Room>();
        foreach (var room in rooms)
        {
            if (AddRoom(room, transform, bottom, top, collection, localLimit)) collection.RoomCount++;
        }

        return collection;
    }

    /// <summary>
    ///     The existing crop box in local coordinates, expanded by the collection margin, or
    ///     <see langword="null" /> when the crop is inactive.
    /// </summary>
    private static PlanBox? GetLocalCropLimit(ViewPlan view)
    {
        try
        {
            if (!view.CropBoxActive) return null;

            var box = view.CropBox;
            var margin = SmartContourUnits.MillimetersToFeet(SmartContourDefaults.CropAreaMarginMillimeters);
            return new PlanBox(box.Min.X - margin, box.Min.Y - margin, box.Max.X + margin, box.Max.Y + margin);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool AddElement(
        Element element,
        View view,
        Transform transform,
        double bottom,
        double top,
        CropCollection collection,
        PlanBox? limit)
    {
        try
        {
            var category = element.Category;
            if (category is null) return false;
            if (category.CategoryType != CategoryType.Model) return false;
            if (IsExcluded(category)) return false;
            if (element.IsHidden(view)) return false;
            if (view.GetCategoryHidden(category.Id)) return false;

            var box = element.get_BoundingBox(null);
            if (box is null || !IntersectsBand(box, bottom, top)) return false;

            var local = ToLocalBox(box, transform);
            if (local.Width <= 0.0 && local.Height <= 0.0) return false;
            if (limit is { } cropLimit && !cropLimit.IntersectsWith(local)) return false;

            collection.Boxes.Add(local);
            return true;
        }
        catch (Exception)
        {
            // An element with unreadable visibility or geometry is left out of the contour.
            return false;
        }
    }

    private static bool AddRoom(
        Room room,
        Transform transform,
        double bottom,
        double top,
        CropCollection collection,
        PlanBox? limit)
    {
        try
        {
            if (room.Area <= 0.0) return false;

            var box = room.get_BoundingBox(null);
            if (box is null || !IntersectsBand(box, bottom, top)) return false;

            var local = ToLocalBox(box, transform);
            if (local.Width <= 0.0 && local.Height <= 0.0) return false;
            if (limit is { } cropLimit && !cropLimit.IntersectsWith(local)) return false;

            collection.Boxes.Add(local);
            return true;
        }
        catch (Exception)
        {
            // An unbounded or unreadable room is left out of the contour.
            return false;
        }
    }

    private static bool IsExcluded(Category category)
    {
        for (var current = category; current is not null; current = current.Parent)
        {
            if (ExcludedCategoryIds.Contains(current.Id.ToLong())) return true;
        }

        return false;
    }

    private static bool IntersectsBand(BoundingBoxXYZ box, double bottom, double top) =>
        box.Min.Z <= top && box.Max.Z >= bottom;

    private static Transform GetCropTransform(ViewPlan view)
    {
        try
        {
            return view.CropBox?.Transform ?? Transform.Identity;
        }
        catch (Exception)
        {
            // A view without a readable crop box is treated as an unrotated plan.
            return Transform.Identity;
        }
    }

    private static double GetCutPlaneZ(ViewPlan view)
    {
        try
        {
            var range = view.GetViewRange();
            var offset = range.GetOffset(PlanViewPlane.CutPlane);
            return (view.GenLevel?.Elevation ?? 0.0) + offset;
        }
        catch (Exception)
        {
            return view.Origin.Z;
        }
    }

    private static PlanBox ToLocalBox(BoundingBoxXYZ box, Transform transform)
    {
        var inverse = transform.Inverse;
        var corners = new[]
        {
            inverse.OfPoint(new XYZ(box.Min.X, box.Min.Y, box.Min.Z)),
            inverse.OfPoint(new XYZ(box.Min.X, box.Max.Y, box.Min.Z)),
            inverse.OfPoint(new XYZ(box.Max.X, box.Min.Y, box.Min.Z)),
            inverse.OfPoint(new XYZ(box.Max.X, box.Max.Y, box.Min.Z))
        };

        return new PlanBox(
            corners.Min(point => point.X),
            corners.Min(point => point.Y),
            corners.Max(point => point.X),
            corners.Max(point => point.Y));
    }

    private static XYZ ToWorld(PlanPoint point, Transform transform, double localZ = 0.0) =>
        transform.OfPoint(new XYZ(point.X, point.Y, localZ));

    private static void Apply(
        Document document,
        ViewPlan view,
        RectilinearContourResult contour,
        Transform transform)
    {
        var currentCropBox = view.CropBox;
        var midZ = (currentCropBox.Min.Z + currentCropBox.Max.Z) / 2.0;
        var loop = BuildCurveLoop(document, contour.Points, transform, midZ);
        if (loop is null)
            throw new InvalidOperationException("Контур обрезки вырожден или самопересекается — обрезка не применена.");

        using var transaction = new Transaction(document, SmartContourConstants.CropTransactionName);
        transaction.Start();
        try
        {
            view.CropBoxActive = true;
            view.CropBox = ExpandCropBox(currentCropBox, contour.Bounds, transform);
            view.GetCropRegionShapeManager().SetCropShape(loop);
            view.CropBoxVisible = false;
            transaction.Commit();
        }
        catch
        {
            transaction.RollBack();
            throw;
        }
    }

    private static CurveLoop? BuildCurveLoop(
        Document document,
        IReadOnlyList<PlanPoint> localPoints,
        Transform transform,
        double localZ)
    {
        var tolerance = Math.Max(SmartContourUnits.MillimetersToFeet(1.0), document.Application.ShortCurveTolerance * 2.0);
        var points = new List<XYZ>(localPoints.Count);
        foreach (var localPoint in localPoints)
        {
            var worldPoint = ToWorld(localPoint, transform, localZ);
            if (points.Count > 0 && points[points.Count - 1].DistanceTo(worldPoint) <= tolerance) continue;
            points.Add(worldPoint);
        }

        while (points.Count > 1 && points[0].DistanceTo(points[points.Count - 1]) <= tolerance)
            points.RemoveAt(points.Count - 1);

        if (points.Count < 3) return null;

        try
        {
            var loop = new CurveLoop();
            for (var index = 0; index < points.Count; index++)
                loop.Append(Line.CreateBound(points[index], points[(index + 1) % points.Count]));

            return loop.IsOpen() ? null : loop;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static BoundingBoxXYZ ExpandCropBox(BoundingBoxXYZ current, PlanBox localBounds, Transform transform)
    {
        var margin = SmartContourUnits.MillimetersToFeet(SmartContourDefaults.CropAreaMarginMillimeters);
        var minZ = current.Min.Z;
        var maxZ = current.Max.Z;
        if (Math.Abs(maxZ - minZ) < 1e-6)
        {
            minZ = -1.0;
            maxZ = 1.0;
        }

        return new BoundingBoxXYZ
        {
            Transform = transform,
            Min = new XYZ(localBounds.MinX - margin, localBounds.MinY - margin, minZ),
            Max = new XYZ(localBounds.MaxX + margin, localBounds.MaxY + margin, maxZ)
        };
    }

    private sealed class CropCollection
    {
        public CropCollection(Transform transform)
        {
            Transform = transform;
        }

        public Transform Transform { get; }

        public List<PlanBox> Boxes { get; } = new();

        public int ElementCount { get; set; }

        public int RoomCount { get; set; }
    }
}
