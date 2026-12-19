using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     The «служебные линии-основы» of the profile targets: a hosted profile element of Revit lives on
///     an edge of a roof or a floor, so an element that cannot be such a host — a railing first of all —
///     gets its path rebuilt with model lines, and the profile is created on those lines. The lines are
///     real model elements and must stay: deleting a line deletes the profiles created on it.
/// </summary>
/// <remarks>
///     A model line is a valid host for <c>NewFascia</c>/<c>NewGutter</c>/<c>NewSlabEdge</c> — verified in
///     Revit 2022: a single reference array of model-line references creates one multi-segment profile
///     along a whole railing path. The lines are put on their own line style
///     (<see cref="LineStyleName" />), so the user can switch them off in the view or a template without
///     losing the profiles; the style is created once per document.
/// </remarks>
internal static class HelperProfileHosts
{
    /// <summary>The name of the line style (subcategory of «Линии») the helper lines are put on.</summary>
    public const string LineStyleName = "BimContour — основа профиля";

    private const double GeometryToleranceFeet = 1e-6;

    /// <summary>
    ///     Finds the helper line style of the document or creates it. The category is a subcategory of
    ///     «Линии»; the caller must be inside a transaction that may change the document.
    /// </summary>
    /// <param name="document">The document that owns the style.</param>
    public static Category GetOrCreateLineStyle(Document document) => FindLineStyle(document)
        ?? document.Settings.Categories.NewSubcategory(
            document.Settings.Categories.get_Item(BuiltInCategory.OST_Lines), LineStyleName);

    /// <summary>
    ///     Finds the helper line style of the document without changing the document; <see langword="null" />
    ///     when no helper line has ever been created in it.
    /// </summary>
    /// <param name="document">The document that may own the style.</param>
    public static Category? FindLineStyle(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var lines = document.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
        foreach (Category subcategory in lines.SubCategories)
        {
            if (string.Equals(subcategory.Name, LineStyleName, StringComparison.Ordinal)) return subcategory;
        }

        return null;
    }

    /// <summary>
    ///     Creates one model line for the curve on the helper line style and returns its reference — the
    ///     reference a hosted profile is created from. The sketch plane is derived from the curve: a
    ///     horizontal curve gets a horizontal plane, an arc its own plane, a slanted line the vertical
    ///     plane through it.
    /// </summary>
    /// <param name="document">The document the line is created in.</param>
    /// <param name="curve">The curve of the line, in the document coordinates.</param>
    /// <param name="lineStyle">The helper line style returned by <see cref="GetOrCreateLineStyle" />.</param>
    /// <returns>The created line and its curve reference, or <see langword="null" /> when the line cannot host a profile.</returns>
    public static HelperLine? CreateLine(Document document, Curve curve, Category lineStyle)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (curve is null) throw new ArgumentNullException(nameof(curve));
        if (lineStyle is null) throw new ArgumentNullException(nameof(lineStyle));

        if (!curve.IsBound) return null;
        if (!TryCreateSketchPlane(document, curve, out var sketchPlane)) return null;

        var modelCurve = document.Create.NewModelCurve(curve, sketchPlane);
        try
        {
            modelCurve.LineStyle = lineStyle.GetGraphicsStyle(GraphicsStyleType.Projection);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // A line without our style is still a valid host; the style only makes it hideable by name.
        }

        var reference = ReadReference(modelCurve);
        return reference is null ? null : new HelperLine(modelCurve, reference, SignatureOf(curve));
    }

    /// <summary>
    ///     Collects the helper lines already present in the document — the lines of a previous run whose
    ///     profile this run must not duplicate. The collection is plain data plus the element id; the
    ///     references are read again right before a profile is created from one.
    /// </summary>
    /// <param name="document">The document to scan.</param>
    /// <param name="lineStyle">The helper line style returned by <see cref="GetOrCreateLineStyle" />.</param>
    public static IReadOnlyList<HelperLine> FindExistingLines(Document document, Category lineStyle)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (lineStyle is null) throw new ArgumentNullException(nameof(lineStyle));

        var result = new List<HelperLine>();
        var projectionStyle = lineStyle.GetGraphicsStyle(GraphicsStyleType.Projection);
        var styleId = projectionStyle.Id;

        foreach (var element in new FilteredElementCollector(document)
                     .OfCategory(BuiltInCategory.OST_Lines)
                     .WhereElementIsNotElementType()
                     .ToElements())
        {
            if (element is not ModelCurve modelCurve) continue;
            if (modelCurve.LineStyle is null) continue;
            if (modelCurve.LineStyle.Id != styleId) continue;

            Curve curve;
            try
            {
                curve = modelCurve.GeometryCurve;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                continue;
            }

            if (curve is null || !curve.IsBound) continue;
            result.Add(new HelperLine(modelCurve, null, SignatureOf(curve)));
        }

        return result;
    }

    /// <summary>Reads the curve reference of a helper line again, right before a profile is created from it.</summary>
    /// <param name="line">The helper line of this run.</param>
    public static Reference? ReadReference(Element line)
    {
        if (line is null) throw new ArgumentNullException(nameof(line));

        if (line is ModelCurve modelCurve)
        {
            var reference = ReadReference(modelCurve);
            if (reference is not null) return reference;
        }

        return null;
    }

    /// <summary>The canonical key of a curve: its endpoints quantized like the edge signatures of the engine.</summary>
    /// <param name="curve">The curve of a helper line.</param>
    public static string SignatureOf(Curve curve) =>
        EdgeReader.SignatureOf(curve.GetEndPoint(0), curve.GetEndPoint(1));

    /// <summary>
    ///     Builds the sketch plane for a curve: a horizontal curve lies in the horizontal plane, an arc
    ///     in its own plane, a slanted line in the vertical plane through it. A curve whose plane cannot
    ///     be built is not used as a helper host.
    /// </summary>
    private static bool TryCreateSketchPlane(Document document, Curve curve, out SketchPlane sketchPlane)
    {
        sketchPlane = null!;

        Plane plane;
        if (curve is Arc arc)
        {
            if (arc.Normal is null || arc.Normal.GetLength() < GeometryToleranceFeet) return false;
            plane = Plane.CreateByNormalAndOrigin(arc.Normal, arc.Center);
        }
        else
        {
            var start = curve.GetEndPoint(0);
            var end = curve.GetEndPoint(1);
            var direction = end.Subtract(start);
            if (direction.GetLength() < GeometryToleranceFeet) return false;

            var horizontal = new XYZ(direction.X, direction.Y, 0);
            if (horizontal.GetLength() < GeometryToleranceFeet)
            {
                // A vertical line: any vertical plane through it works.
                plane = Plane.CreateByNormalAndOrigin(XYZ.BasisX, start);
            }
            else if (Math.Abs(direction.Z) < GeometryToleranceFeet)
            {
                // A horizontal line: the horizontal plane gives the profile the same orientation as a
                // roof eave edge does.
                plane = Plane.CreateByNormalAndOrigin(XYZ.BasisZ, start);
            }
            else
            {
                // A slanted line: the vertical plane through it, normal horizontal and perpendicular.
                var normal = horizontal.CrossProduct(XYZ.BasisZ);
                if (normal.GetLength() < GeometryToleranceFeet) return false;
                plane = Plane.CreateByNormalAndOrigin(normal.Normalize(), start);
            }
        }

        try
        {
            sketchPlane = SketchPlane.Create(document, plane);
            return true;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return false;
        }
    }

    private static Reference? ReadReference(ModelCurve modelCurve)
    {
        try
        {
            var options = new Options { ComputeReferences = true, DetailLevel = ViewDetailLevel.Fine };
            var geometry = modelCurve.get_Geometry(options);
            if (geometry is not null)
            {
                foreach (var geometryObject in geometry)
                {
                    if (geometryObject is Curve { Reference: { } reference }) return reference;
                }
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // Fall through to the curve property below.
        }

        try
        {
            return modelCurve.GeometryCurve?.Reference;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return null;
        }
    }
}

/// <summary>
///     One helper model line: the line element of this run, its reference — filled only right before a
///     profile is created from it — and the canonical signature of its curve, which matches the line
///     created by a previous run to the railing path curve of this one.
/// </summary>
internal sealed class HelperLine
{
    /// <summary>Creates the helper line snapshot.</summary>
    /// <param name="element">The model line element.</param>
    /// <param name="reference">The curve reference, or <see langword="null" /> for a line of a previous run whose reference is read lazily.</param>
    /// <param name="signature">The canonical signature of the line curve.</param>
    public HelperLine(Element element, Reference? reference, string signature)
    {
        Element = element;
        Reference = reference;
        Signature = signature;
    }

    /// <summary>The model line element; a line of a previous run must stay in the model.</summary>
    public Element Element { get; }

    /// <summary>The curve reference the profile is created from; <see langword="null" /> until it is read.</summary>
    public Reference? Reference { get; }

    /// <summary>The canonical signature of the line curve, equal across geometry reads and runs.</summary>
    public string Signature { get; }
}
