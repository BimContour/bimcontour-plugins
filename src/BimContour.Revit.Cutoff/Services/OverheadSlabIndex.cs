using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.Cutoff.Core.Planning;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Индекс перекрытий документа для поиска низа перекрытия лучом вверх: солиды перекрытий с
///     габаритом всего перекрытия и быстрым отсевом по габариту. Индекс строится один раз на
///     операцию и переиспользуется всеми проходами анализа — иначе на большой модели геометрия
///     всех перекрытий читалась бы трижды за прогон. Логика перенесена из прежней редакции
///     (<c>RoomHeightToSlab.FloorSolid</c> / <c>NearestUnderside</c>).
/// </summary>
internal sealed class OverheadSlabIndex
{
    private const double MillimetresPerFoot = RoomHeightLimits.MillimetresPerFoot;
    private const double MinRoomHeightFeet = RoomHeightLimits.MinRoomHeightMm / MillimetresPerFoot;
    private const double RayStartOffsetFeet = RoomHeightLimits.RayStartOffsetMm / MillimetresPerFoot;
    private const double RayLengthFeet = RoomHeightLimits.RayLengthMm / MillimetresPerFoot;
    private const double BoundsEpsilonFeet = RoomHeightLimits.BoundsEpsilonFeet;

    private readonly List<SlabSolid> _solids;

    private OverheadSlabIndex(List<SlabSolid> solids)
    {
        _solids = solids;
    }

    /// <summary>Собирает солиды всех перекрытий активного документа (перекрытия связей не читаются).</summary>
    public static OverheadSlabIndex Build(Document document)
    {
        var solids = new List<SlabSolid>();
        var geometryOptions = new Options
        {
            DetailLevel = ViewDetailLevel.Fine,
            IncludeNonVisibleObjects = false
        };

        foreach (var floor in new FilteredElementCollector(document).OfClass(typeof(Floor)).Cast<Floor>())
        {
            // Габарит читается один раз на перекрытие: именно он отсеивает солиды по X/Y и по Z,
            // а геометрия нужна только тем перекрытиям, которые прошли отсев.
            BoundingBoxXYZ? box = null;
            try
            {
                box = floor.get_BoundingBox(null);
            }
            catch (Exception)
            {
                // Перекрытие без габарита (повреждённая геометрия) — луч его не увидит.
            }

            GeometryElement? geometry = null;
            try
            {
                geometry = floor.get_Geometry(geometryOptions);
            }
            catch (Exception)
            {
                // Геометрия перекрытия не читается — пропускаем перекрытие, а не всю операцию.
            }

            if (geometry is null) continue;
            foreach (var solid in Solids(geometry))
                solids.Add(new SlabSolid(floor, solid, box));
        }

        return new OverheadSlabIndex(solids);
    }

    /// <summary>Сколько солидов перекрытий попало в индекс (для сообщений и отчёта).</summary>
    public int SolidCount => _solids.Count;

    /// <summary>
    ///     Ищет ближайший низ перекрытия над точкой: луч от <paramref name="baseZ" /> + 1 мм вверх на
    ///     100 м, берётся нижний конец найденного сегмента. Перекрытия ближе 500 мм над низом
    ///     помещения не считаются (защита от плиты пола/подиума).
    /// </summary>
    /// <param name="point">Точка над помещением.</param>
    /// <param name="baseZ">Фактический низ помещения (проектные координаты, футы).</param>
    /// <returns>Отметка низа и перекрытие или <see langword="null" />, если перекрытия нет.</returns>
    public FoundUnderside? FindUnderside(XYZ point, double baseZ)
    {
        var ray = Line.CreateBound(
            new XYZ(point.X, point.Y, baseZ + RayStartOffsetFeet),
            new XYZ(point.X, point.Y, baseZ + RayLengthFeet));

        var best = double.MaxValue;
        Floor? bestFloor = null;

        using var options = new SolidCurveIntersectionOptions();
        foreach (var item in _solids)
        {
            var box = item.Box;
            if (box is not null
                && (point.X < box.Min.X - BoundsEpsilonFeet
                    || point.X > box.Max.X + BoundsEpsilonFeet
                    || point.Y < box.Min.Y - BoundsEpsilonFeet
                    || point.Y > box.Max.Y + BoundsEpsilonFeet
                    || box.Max.Z <= baseZ + MinRoomHeightFeet))
            {
                continue;
            }

            SolidCurveIntersection intersection;
            try
            {
                intersection = item.Solid.IntersectWithCurve(ray, options);
            }
            catch (Exception)
            {
                // Солид не пересекается с лучом на этом участке — следующий.
                continue;
            }

            for (var index = 0; index < intersection.SegmentCount; index++)
            {
                var segment = intersection.GetCurveSegment(index);
                var z = Math.Min(segment.GetEndPoint(0).Z, segment.GetEndPoint(1).Z);
                if (z <= baseZ + MinRoomHeightFeet || z >= best) continue;
                best = z;
                bestFloor = item.Floor;
            }
        }

        return bestFloor is null ? null : new FoundUnderside(best, bestFloor);
    }

    /// <summary>Рекурсивно обходит геометрию и отдаёт солиды с ненулевым объёмом (включая вложенные).</summary>
    internal static IEnumerable<Solid> Solids(GeometryElement? geometry)
    {
        if (geometry is null) yield break;

        foreach (var item in geometry)
        {
            if (item is Solid solid && solid.Volume > RoomHeightLimits.SolidVolumeEpsilon)
            {
                yield return solid;
                continue;
            }

            if (item is GeometryInstance instance)
            {
                foreach (var nested in Solids(instance.GetInstanceGeometry())) yield return nested;
            }
        }
    }

    /// <summary>Найденный низ перекрытия: отметка (футы) и перекрытие, которому принадлежит солид.</summary>
    internal readonly struct FoundUnderside
    {
        public FoundUnderside(double z, Floor floor)
        {
            Z = z;
            Floor = floor;
        }

        /// <summary>Отметка низа перекрытия, футы.</summary>
        public double Z { get; }

        /// <summary>Перекрытие, давшее отметку.</summary>
        public Floor Floor { get; }
    }

    private sealed class SlabSolid
    {
        public SlabSolid(Floor floor, Solid solid, BoundingBoxXYZ? box)
        {
            Floor = floor;
            Solid = solid;
            Box = box;
        }

        public Floor Floor { get; }

        public Solid Solid { get; }

        public BoundingBoxXYZ? Box { get; }
    }
}
