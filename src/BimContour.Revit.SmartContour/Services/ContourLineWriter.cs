using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.SmartContour.Core.Contours;
using BimContour.Revit.SmartContour.Core.Settings;
using BimContour.Revit.SmartContour.Core.Union;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.SmartContour.Services;

/// <summary>
///     Draws the union contour as detail lines on the active plan. Perimeter and opening lines share
///     one line style, inner edges get a second one; both styles are created on first use and the
///     previous run's lines are deleted by style, so repeated runs do not pile up duplicates.
/// </summary>
public sealed class ContourLineWriter
{
    private const int ProgressStep = 100;

    /// <summary>
    ///     Creates the contour lines and returns their count. The whole write — line styles, deletion
    ///     of the previous lines and the new lines — is one transaction, so Ctrl+Z undoes it whole.
    /// </summary>
    public int Write(
        View view,
        PlanUnionResult union,
        UnionContourOptions options,
        Action<ProgressReport>? progress = null)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (union is null) throw new ArgumentNullException(nameof(union));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var document = view.Document;
        var total = union.PerimeterGroups.Count + union.HoleGroups.Count;
        if (options.ShowInnerEdges) total += union.InnerGroups.Count;

        using var transaction = new Transaction(document, SmartContourConstants.UnionTransactionName);
        transaction.Start();
        try
        {
            var perimeterStyle = EnsureLineStyle(
                document,
                SmartContourConstants.PerimeterLineStyleName,
                new Color(0, 112, 192));
            var innerStyle = options.ShowInnerEdges
                ? EnsureLineStyle(document, SmartContourConstants.InnerLineStyleName, new Color(230, 126, 34))
                : ElementId.InvalidElementId;

            if (options.RemovePreviousLines) DeletePreviousLines(document, view, perimeterStyle, innerStyle);

            var created = 0;
            CreateLines(document, view, union.PerimeterGroups, perimeterStyle, total, ref created, progress);
            CreateLines(document, view, union.HoleGroups, perimeterStyle, total, ref created, progress);
            if (options.ShowInnerEdges)
                CreateLines(document, view, union.InnerGroups, innerStyle, total, ref created, progress);

            transaction.Commit();
            return created;
        }
        catch
        {
            transaction.RollBack();
            throw;
        }
    }

    private static void CreateLines(
        Document document,
        View view,
        IReadOnlyList<ContourGroup> groups,
        ElementId styleId,
        int total,
        ref int created,
        Action<ProgressReport>? progress)
    {
        if (styleId == ElementId.InvalidElementId) return;

        var z = view.Origin.Z;
        var tolerance = document.Application.ShortCurveTolerance;
        foreach (var group in groups)
        {
            var start = new XYZ(group.Start.X, group.Start.Y, z);
            var end = new XYZ(group.End.X, group.End.Y, z);
            if (start.DistanceTo(end) <= tolerance) continue;

            try
            {
                var curve = document.Create.NewDetailCurve(view, Line.CreateBound(start, end));
                curve.LineStyle = document.GetElement(styleId);
                created++;
            }
            catch (Exception)
            {
                // A degenerate line must not abort the rest of the contour.
            }

            if (created % ProgressStep == 0)
                progress?.Invoke(new ProgressReport($"Линии контура: {created} из {total}", created, total));
        }
    }

    private static void DeletePreviousLines(Document document, View view, ElementId perimeterStyle, ElementId innerStyle)
    {
        var ids = new List<ElementId>();
        // DetailLine exists in the API but not in Revit's native object model, so the class filter
        // rejects it ("Input type(Autodesk.Revit.DB.DetailLine)…, try CurveElement instead"); the
        // filter runs on CurveElement and the detail lines are picked out afterwards.
        var lines = document.CollectElements(view.Id)
            .OfClass<CurveElement>()
            .ToElements()
            .OfType<DetailLine>();
        foreach (var line in lines)
        {
            try
            {
                var styleId = line.LineStyle?.Id;
                if (styleId is null) continue;
                if (styleId == perimeterStyle || (innerStyle != ElementId.InvalidElementId && styleId == innerStyle))
                    ids.Add(line.Id);
            }
            catch (Exception)
            {
                // A line whose style cannot be read is left in place.
            }
        }

        if (ids.Count > 0) document.Delete(ids);
    }

    private static ElementId EnsureLineStyle(Document document, string name, Color color)
    {
        var linesCategory = document.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
        Category? subCategory = null;
        var iterator = linesCategory.SubCategories.ForwardIterator();
        while (iterator.MoveNext())
        {
            if (iterator.Current is Category candidate && string.Equals(candidate.Name, name, StringComparison.Ordinal))
            {
                subCategory = candidate;
                break;
            }
        }

        if (subCategory is null)
        {
            subCategory = document.Settings.Categories.NewSubcategory(linesCategory, name);
            try
            {
                subCategory.LineColor = color;
                subCategory.SetLineWeight(3, GraphicsStyleType.Projection);
            }
            catch (Exception)
            {
                // The style exists either way; its appearance is best effort.
            }
        }

        return subCategory.GetGraphicsStyle(GraphicsStyleType.Projection)?.Id ?? ElementId.InvalidElementId;
    }
}
