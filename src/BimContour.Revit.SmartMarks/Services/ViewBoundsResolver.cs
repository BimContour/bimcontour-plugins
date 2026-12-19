using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.SmartMarks.Core.Geometry;

namespace BimContour.Revit.SmartMarks.Services;

/// <summary>
///     Resolves the visible area of the plan in model coordinates. Outside placement uses the nearest
///     edge of this rectangle; when the view has no active crop box the room bounds plus a generous
///     margin are used instead.
/// </summary>
public sealed class ViewBoundsResolver
{
    /// <summary>Resolves the view bounds around the given room rectangles.</summary>
    public PlanRect Resolve(View view, IReadOnlyList<PlanRect> roomBounds)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (roomBounds is null) throw new ArgumentNullException(nameof(roomBounds));

        var crop = view.CropBox;
        if (view.CropBoxActive && crop is not null)
        {
            var transform = crop.Transform ?? Transform.Identity;
            var minX = double.MaxValue;
            var minY = double.MaxValue;
            var maxX = double.MinValue;
            var maxY = double.MinValue;
            for (var index = 0; index < 8; index++)
            {
                var x = (index & 1) == 0 ? crop.Min.X : crop.Max.X;
                var y = (index & 2) == 0 ? crop.Min.Y : crop.Max.Y;
                var z = (index & 4) == 0 ? crop.Min.Z : crop.Max.Z;
                var point = transform.OfPoint(new XYZ(x, y, z));
                var mm = RevitUnits.ToMillimeters(point);
                if (mm.X < minX) minX = mm.X;
                if (mm.Y < minY) minY = mm.Y;
                if (mm.X > maxX) maxX = mm.X;
                if (mm.Y > maxY) maxY = mm.Y;
            }

            var cropRect = new PlanRect(minX, minY, maxX, maxY);
            if (cropRect.IsValid) return cropRect;
        }

        if (roomBounds.Count == 0) return new PlanRect(-10_000, -10_000, 10_000, 10_000);

        var boundsMinX = double.MaxValue;
        var boundsMinY = double.MaxValue;
        var boundsMaxX = double.MinValue;
        var boundsMaxY = double.MinValue;
        foreach (var rect in roomBounds)
        {
            if (rect.MinX < boundsMinX) boundsMinX = rect.MinX;
            if (rect.MinY < boundsMinY) boundsMinY = rect.MinY;
            if (rect.MaxX > boundsMaxX) boundsMaxX = rect.MaxX;
            if (rect.MaxY > boundsMaxY) boundsMaxY = rect.MaxY;
        }

        return new PlanRect(boundsMinX, boundsMinY, boundsMaxX, boundsMaxY).Inflate(3_000.0);
    }
}
