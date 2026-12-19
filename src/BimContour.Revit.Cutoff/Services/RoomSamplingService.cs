using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.Cutoff.Core.Planning;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Точки, из которых для помещения пускаются лучи вверх: точка размещения и середины сегментов
///     контура, сдвинутые на 100 мм внутрь помещения (чтобы луч не задел стену). Сложные контуры
///     распределяются равномерно по «хвосту» — максимум 12 сэмплов. Логика перенесена из
///     прежней редакции (<c>RoomHeightToSlab.Samples</c>).
/// </summary>
internal static class RoomSamplingService
{
    private const double MillimetresPerFoot = RoomHeightLimits.MillimetresPerFoot;
    private const double InsetFeet = RoomHeightLimits.SampleInsetMm / MillimetresPerFoot;
    private const double DedupFeet = RoomHeightLimits.SampleDedupMm / MillimetresPerFoot;

    /// <summary>Возвращает до <see cref="RoomHeightLimits.MaxSamples" /> точек над помещением.</summary>
    /// <param name="room">Помещение документа.</param>
    public static List<XYZ> Samples(Room room)
    {
        var result = new List<XYZ>();
        var location = (room.Location as LocationPoint)?.Point;
        if (location is not null) result.Add(location);

        IList<IList<BoundarySegment>>? loops = null;
        try
        {
            using var boundaryOptions = new SpatialElementBoundaryOptions();
            loops = room.GetBoundarySegments(boundaryOptions);
        }
        catch (Exception)
        {
            // Контуры не читаются (помещение в группе/битая геометрия) — останется точка размещения.
        }

        if (loops is not null && location is not null)
        {
            foreach (var loop in loops)
            {
                foreach (var segment in loop)
                {
                    var midpoint = segment.GetCurve().Evaluate(0.5, true);
                    var toward = new XYZ(location.X - midpoint.X, location.Y - midpoint.Y, 0);
                    if (toward.GetLength() > 1e-8) midpoint = midpoint + toward.Normalize().Multiply(InsetFeet);
                    if (!result.Any(existing => existing.DistanceTo(midpoint) < DedupFeet)) result.Add(midpoint);
                }
            }
        }

        if (result.Count <= RoomHeightLimits.MaxSamples) return result;

        // Точка размещения сохраняется всегда, остальные 11 точек распределяются по контуру.
        var distributed = new List<XYZ> { result[0] };
        var boundary = result.Skip(1).ToList();
        var slots = RoomHeightLimits.MaxSamples - 1;
        for (var index = 0; index < slots; index++)
        {
            var boundaryIndex = slots == 1
                ? 0
                : (int)Math.Round(index * (boundary.Count - 1.0) / (slots - 1.0));
            var point = boundary[boundaryIndex];
            if (!distributed.Any(existing => existing.DistanceTo(point) < DedupFeet)) distributed.Add(point);
        }

        return distributed;
    }
}
