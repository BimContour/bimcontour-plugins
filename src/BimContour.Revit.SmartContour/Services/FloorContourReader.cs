using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartContour.Core.Geometry;
using BimContour.Revit.SmartContour.Core.Settings;
using BimContour.Revit.SmartContour.Core.Union;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.SmartContour.Services;

/// <summary>
///     Reads the selected floors (or the floors of the active level), converts their top-face loops
///     to plan polygons and builds the union outline. Shared by the floor contour tool and the
///     dimension chain tool, so both work on exactly the same contour.
/// </summary>
public sealed class FloorContourReader
{
    /// <summary>Reads and unions the floors of the active plan view.</summary>
    public FloorContourRead Read(
        UIApplication uiApplication,
        UnionContourOptions options,
        Action<ProgressReport>? progress = null)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var uiDocument = uiApplication.ActiveUIDocument
                         ?? throw new InvalidOperationException("Откройте документ, чтобы прочитать перекрытия.");
        var document = uiDocument.Document;

        if (document.ActiveView is not ViewPlan view)
            throw new InvalidOperationException("Инструмент работает на плане: откройте вид в плане.");

        var floors = ResolveFloors(uiDocument, view);
        var polygons = new List<PlanPolygon>(floors.Count);
        var done = 0;
        foreach (var floor in floors)
        {
            done++;
            progress?.Invoke(new ProgressReport($"Чтение перекрытия {done} из {floors.Count}", done, floors.Count + 1));
            try
            {
                polygons.AddRange(ReadFloorPolygons(floor));
            }
            catch (Exception)
            {
                // A floor with unreadable geometry is skipped; the remaining floors still form the contour.
            }
        }

        progress?.Invoke(new ProgressReport("Построение общего контура…", floors.Count, floors.Count + 1));
        var union = polygons.Count == 0
            ? PlanUnionResult.Empty
            : PlanUnionOutlineBuilder.Build(polygons, options);

        return new FloorContourRead(view, floors, union);
    }

    private static List<Floor> ResolveFloors(UIDocument uiDocument, ViewPlan view)
    {
        var document = uiDocument.Document;
        var selection = uiDocument.Selection.GetElementIds();
        if (selection.Count > 0)
        {
            var selectedFloors = selection
                .Select(document.GetElement)
                .OfType<Floor>()
                .ToList();
            if (selectedFloors.Count == 0)
                throw new InvalidOperationException("Среди выделенных элементов нет перекрытий. Выделите перекрытия или снимите выделение.");

            return selectedFloors;
        }

        var level = view.GenLevel;
        var onLevel = document.CollectElements()
            .OfClass<Floor>()
            .ToElements()
            .Cast<Floor>()
            .Where(floor => level is null || floor.LevelId == level.Id)
            .ToList();
        if (onLevel.Count > 0) return onLevel;

        var allFloors = document.CollectElements()
            .OfClass<Floor>()
            .ToElements()
            .Cast<Floor>()
            .ToList();
        if (allFloors.Count == 0)
            throw new InvalidOperationException("В документе нет перекрытий для построения контура.");

        return allFloors;
    }

    private static List<PlanPolygon> ReadFloorPolygons(Floor floor)
    {
        var polygons = new List<PlanPolygon>();
        var references = HostObjectUtils.GetTopFaces(floor);
        foreach (var reference in references)
        {
            var face = floor.GetGeometryObjectFromReference(reference) as Face;
            if (face is null) continue;

            var loops = face.GetEdgesAsCurveLoops()
                .Select(ToPlanLoop)
                .Where(loop => loop.Count >= 3)
                .ToList();
            if (loops.Count == 0) continue;

            var outerIndex = 0;
            var outerArea = -1.0;
            for (var index = 0; index < loops.Count; index++)
            {
                var area = Math.Abs(PlanarGeometry.SignedArea(loops[index]));
                if (area <= outerArea) continue;

                outerArea = area;
                outerIndex = index;
            }

            var holes = new List<IReadOnlyList<PlanPoint>>();
            for (var index = 0; index < loops.Count; index++)
            {
                if (index == outerIndex) continue;
                holes.Add(loops[index]);
            }

            polygons.Add(new PlanPolygon(floor.Id.ToLong(), loops[outerIndex], holes));
        }

        return polygons;
    }

    private static List<PlanPoint> ToPlanLoop(CurveLoop loop)
    {
        var points = new List<PlanPoint>();
        foreach (var curve in loop)
        {
            foreach (var point in curve.Tessellate())
            {
                var planPoint = new PlanPoint(point.X, point.Y);
                if (points.Count > 0 && points[points.Count - 1].IsCloseTo(planPoint, 1e-9)) continue;
                points.Add(planPoint);
            }
        }

        while (points.Count > 1 && points[0].IsCloseTo(points[points.Count - 1], 1e-9))
            points.RemoveAt(points.Count - 1);

        return points;
    }
}

/// <summary>The result of reading the floors: the active plan, the floors and their union outline.</summary>
public sealed class FloorContourRead
{
    /// <summary>Creates the read result.</summary>
    public FloorContourRead(ViewPlan view, IReadOnlyList<Floor> floors, PlanUnionResult union)
    {
        View = view ?? throw new ArgumentNullException(nameof(view));
        Floors = floors ?? throw new ArgumentNullException(nameof(floors));
        Union = union ?? throw new ArgumentNullException(nameof(union));
    }

    /// <summary>The active plan view.</summary>
    public ViewPlan View { get; }

    /// <summary>The floors whose top faces were read.</summary>
    public IReadOnlyList<Floor> Floors { get; }

    /// <summary>The union outline of the floors.</summary>
    public PlanUnionResult Union { get; }
}
