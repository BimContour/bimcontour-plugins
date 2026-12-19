using System;
using System.Collections.Generic;
using System.Globalization;
using BimContour.Revit.Tep.Core.Model;
using Clipper2Lib;

namespace BimContour.Revit.Tep.Core.Geometry;

/// <summary>
///     Результат объединения полигонов в плане: площадь и периметр внешних контуров.
/// </summary>
public sealed class TepContourUnionResult
{
    /// <summary>Создаёт результат объединения.</summary>
    public TepContourUnionResult(
        double areaSquareMeters,
        double perimeterMeters,
        int outerContourCount,
        int holeCount,
        IReadOnlyList<IReadOnlyList<TepPoint2>>? outerContours = null)
    {
        AreaSquareMeters = areaSquareMeters;
        PerimeterMeters = perimeterMeters;
        OuterContourCount = outerContourCount;
        HoleCount = holeCount;
        OuterContours = outerContours ?? Array.Empty<IReadOnlyList<TepPoint2>>();
    }

    /// <summary>Площадь внутри внешних контуров, м² (дырки/дворы не вычитаются).</summary>
    public double AreaSquareMeters { get; }

    /// <summary>Суммарная длина внешних контуров, м.</summary>
    public double PerimeterMeters { get; }

    /// <summary>Количество внешних контуров (здание может распадаться на несколько частей).</summary>
    public int OuterContourCount { get; }

    /// <summary>Количество внутренних контуров (дырки: дворы, атриумы и т. п.).</summary>
    public int HoleCount { get; }

    /// <summary>Внешние контуры в метрах (для показа/создания проверочного перекрытия).</summary>
    public IReadOnlyList<IReadOnlyList<TepPoint2>> OuterContours { get; }

    /// <summary>Пустое объединение — контуров нет.</summary>
    public static TepContourUnionResult Empty { get; } = new(0, 0, 0, 0);
}

/// <summary>
///     Объединение контуров в плане на Clipper2: используется для построения контура ГНС этажа
///     (объединение плит перекрытия и полос стен и панелей витража) и расчёта площади/периметра
///     внешних границ.
/// </summary>
/// <remarks>
///     Координаты — метры. Ориентация входных полигонов нормализуется: внешние — против часовой стрелки.
///     После <c>Clipper.Union</c> Clipper2 выдаёт внешние контуры с положительной площадью, дырки — с
///     отрицательной, поэтому площадь/периметр считаются только по положительным контурам: так
///     «площадь по внешнему контуру» не уменьшается на внутренние дворы (это осознанное допущение MVP).
///     Внешние контуры перед возвратом чистятся и повторно объединяются Clipper2
///     (<see cref="CleanOuterContour" /> + повторный <c>Union</c>): объединение может дать контур с
///     самокасанием или самопересечением, а Revit отказывается строить проверочное перекрытие по такому
///     контуру («curve loops cannot compose a valid boundary»). Повторное объединение разрешает
///     самопересечение в простые петли, не удаляя куски контура; оставшееся самокасание в вершине
///     разрешается разбиением контура на простые петли (<see cref="SplitRepeatedVertices" />); из петель
///     остаются только контуры площадью не меньше <c>minimumOuterAreaSquareMeters</c>.
/// </remarks>
public static class TepContourUnion
{
    /// <summary>Допуск при чистке контура, м (0,001 мм): точки ближе считаются одним узлом.</summary>
    private const double CleanToleranceMeters = 1e-6;

    /// <summary>Знаков после запятой в ключе вершины (координаты в метрах, как <see cref="CleanToleranceMeters" />).</summary>
    private const int VertexKeyDecimals = 6;

    /// <summary>Ограничение числа проходов чистки — защита от зацикливания на вырожденном контуре.</summary>
    private const int MaxCleanPasses = 32;

    /// <summary>
    ///     Чистит внешний контур, не меняя его геометрию: убирает повторяющиеся подряд точки (включая
    ///     замыкающую) и вершины, лежащие на прямых участках. Самокасания и самопересечения этот метод не
    ///     исправляет — их разрешает повторное объединение в <see cref="Union" />, потому что удаление
    ///     петли меняло бы площадь контура.
    /// </summary>
    /// <param name="contour">Внешний контур в метрах (без повторяющейся замыкающей точки).</param>
    /// <returns>
    ///     Очищенный контур; пустой, если после чистки осталось меньше трёх точек или точки не конечны.
    /// </returns>
    public static IReadOnlyList<TepPoint2> CleanOuterContour(IReadOnlyList<TepPoint2> contour)
    {
        if (contour is null || contour.Count < 3) return Array.Empty<TepPoint2>();

        var ring = new List<TepPoint2>(contour.Count);
        foreach (TepPoint2 point in contour)
        {
            if (double.IsNaN(point.X) || double.IsNaN(point.Y) || double.IsInfinity(point.X) || double.IsInfinity(point.Y))
                return Array.Empty<TepPoint2>();
            ring.Add(point);
        }

        for (var pass = 0; pass < MaxCleanPasses; pass++)
        {
            var changed = RemoveConsecutiveDuplicates(ring);
            changed |= RemoveCollinearPoints(ring);
            if (!changed) break;
        }

        return ring.Count >= 3 ? ring : Array.Empty<TepPoint2>();
    }

    /// <summary>
    ///     Разбивает контур, касающийся сам себя вершиной (одна и та же точка встречается дважды), на
    ///     простые петли: такой «пережатый» контур Revit отклоняет как самопересекающийся
    ///     («curve loops cannot compose a valid boundary»), а площадь и периметр при разбиении не
    ///     меняются — петли делят только общую вершину. Контур без повторных вершин возвращается
    ///     одним элементом.
    /// </summary>
    /// <param name="contour">Внешний контур в метрах (без повторяющейся замыкающей точки).</param>
    /// <returns>Простые петли контура, очищенные от повторов и вершин на прямых.</returns>
    public static IReadOnlyList<IReadOnlyList<TepPoint2>> SplitRepeatedVertices(IReadOnlyList<TepPoint2> contour)
    {
        var rings = new List<IReadOnlyList<TepPoint2>>();
        if (contour is null || contour.Count < 3) return rings;

        var pending = new Stack<List<TepPoint2>>();
        pending.Push(new List<TepPoint2>(contour));
        while (pending.Count > 0)
        {
            List<TepPoint2> ring = pending.Pop();
            if (ring.Count < 3) continue;

            if (!TryFindRepeatedVertex(ring, out int start, out int repeat))
            {
                IReadOnlyList<TepPoint2> cleaned = CleanOuterContour(ring);
                if (cleaned.Count >= 3) rings.Add(cleaned);
                continue;
            }

            // Петля между двумя вхождениями одной вершины — простой контур. Остаток кольца замыкается
            // через ту же вершину и проверяется рекурсивно: повторов вершин может быть несколько.
            var loop = ring.GetRange(start, repeat - start);
            var rest = new List<TepPoint2>(ring.Count - loop.Count);
            rest.Add(ring[repeat]);
            for (var index = repeat + 1; index < ring.Count; index++) rest.Add(ring[index]);
            for (var index = 0; index < start; index++) rest.Add(ring[index]);

            pending.Push(rest);
            pending.Push(loop);
        }

        return rings;
    }

    /// <summary>Ищет вершину, встретившуюся в кольце дважды (самокасание контура в вершине).</summary>
    private static bool TryFindRepeatedVertex(List<TepPoint2> ring, out int first, out int second)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < ring.Count; index++)
        {
            string key = VertexKey(ring[index]);
            if (seen.TryGetValue(key, out int seenIndex))
            {
                first = seenIndex;
                second = index;
                return true;
            }

            seen[key] = index;
        }

        first = 0;
        second = 0;
        return false;
    }

    /// <summary>
    ///     Ключ вершины для поиска повторов: координаты округлены до <see cref="VertexKeyDecimals" />
    ///     знаков (как в чистке контура), «−0» приводится к «0».
    /// </summary>
    private static string VertexKey(TepPoint2 point)
    {
        double x = Math.Round(point.X, VertexKeyDecimals) + 0.0;
        double y = Math.Round(point.Y, VertexKeyDecimals) + 0.0;
        return x.ToString("R", CultureInfo.InvariantCulture) + "|" + y.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     Объединяет полигоны и возвращает характеристики внешних контуров.
    /// </summary>
    /// <param name="polygons">Полигоны в метрах; пустые и вырожденные игнорируются.</param>
    /// <param name="gapClosingMeters">
    ///     Радиус замыкания щелей (морфологическое закрытие): 0 — без замыкания. Замыкание склеивает
    ///     разрывы меньше 2×радиуса, но может слегка скруглять углы.
    /// </param>
    /// <param name="minimumOuterAreaSquareMeters">Минимальная площадь внешнего контура; меньшие отбрасываются как шум.</param>
    public static TepContourUnionResult Union(
        IReadOnlyList<IReadOnlyList<TepPoint2>> polygons,
        double gapClosingMeters,
        double minimumOuterAreaSquareMeters)
    {
        if (polygons is null || polygons.Count == 0) return TepContourUnionResult.Empty;

        var subject = new PathsD(polygons.Count);
        foreach (IReadOnlyList<TepPoint2> polygon in polygons)
        {
            PathD? path = ToPath(polygon);
            if (path is not null) subject.Add(path);
        }

        if (subject.Count == 0) return TepContourUnionResult.Empty;

        PathsD merged;
        var holes = 0;
        try
        {
            merged = Clipper.Union(subject, FillRule.NonZero);
            if (gapClosingMeters > 0)
            {
                PathsD closed = Clipper.InflatePaths(merged, gapClosingMeters, Clipper2Lib.JoinType.Miter, EndType.Polygon, 2.0, 2, 0.0);
                merged = Clipper.InflatePaths(closed, -gapClosingMeters, Clipper2Lib.JoinType.Miter, EndType.Polygon, 2.0, 2, 0.0);
            }

            holes = CountHoles(merged);
            merged = ResolveSimpleContours(merged);
        }
        catch (Exception)
        {
            return TepContourUnionResult.Empty;
        }

        double totalArea = 0;
        double totalPerimeter = 0;
        var outer = 0;
        var outerContours = new List<IReadOnlyList<TepPoint2>>();
        foreach (PathD path in merged)
        {
            if (path.Count < 3) continue;
            if (Clipper.Area(path) <= 0) continue;

            // Clipper2 иногда возвращает контур, касающийся сам себя вершиной (при объединении сложных
            // плит и стен): Revit такое перекрытие не принимает, поэтому контур разбивается на простые
            // петли — площадь и периметр от разбиения не меняются.
            foreach (IReadOnlyList<TepPoint2> contour in SplitRepeatedVertices(ToPoints(path)))
            {
                if (contour.Count < 3) continue;

                double area = Math.Abs(SignedArea(contour));
                if (area < minimumOuterAreaSquareMeters) continue;

                outer++;
                totalArea += area;
                totalPerimeter += Perimeter(contour);
                outerContours.Add(contour);
            }
        }

        return new TepContourUnionResult(totalArea, totalPerimeter, outer, holes, outerContours);
    }

    /// <summary>
    ///     Площадь пересечения двух полигонов в плане: сколько площади занимают оба контура одновременно.
    /// </summary>
    /// <param name="first">Первый полигон в метрах (без повторяющейся замыкающей точки).</param>
    /// <param name="second">Второй полигон в метрах (без повторяющейся замыкающей точки).</param>
    /// <returns>
    ///     Площадь общей части, м²; 0, если полигоны не пересекаются или вход вырожден (меньше трёх
    ///     точек, нечисловые координаты, сбой Clipper2).
    /// </returns>
    public static double OverlapAreaSquareMeters(IReadOnlyList<TepPoint2> first, IReadOnlyList<TepPoint2> second)
    {
        PathD? firstPath = first is null ? null : ToPath(first);
        PathD? secondPath = second is null ? null : ToPath(second);
        if (firstPath is null || secondPath is null) return 0;

        try
        {
            PathsD subject = new(1);
            subject.Add(firstPath);
            PathsD clip = new(1);
            clip.Add(secondPath);
            PathsD overlap = Clipper.Intersect(subject, clip, FillRule.NonZero, 2);

            double area = 0;
            foreach (PathD path in overlap)
            {
                if (path.Count < 3) continue;
                area += Math.Abs(Clipper.Area(path));
            }

            return area;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>Количество внутренних контуров (дырок) в результате объединения.</summary>
    private static int CountHoles(PathsD paths)
    {
        var holes = 0;
        foreach (PathD path in paths)
        {
            if (path.Count >= 3 && Clipper.Area(path) < 0) holes++;
        }

        return holes;
    }

    /// <summary>
    ///     Разрешает самопересечения и самокасания внешних контуров повторным объединением Clipper2:
    ///     контур с самопересечением разбивается на простые петли (куски контура не удаляются), после
    ///     чего Revit принимает границу перекрытия. Дырки (отрицательные контуры) сюда не передаются —
    ///     они только считаются.
    /// </summary>
    private static PathsD ResolveSimpleContours(PathsD merged)
    {
        var outerPaths = new PathsD(merged.Count);
        foreach (PathD path in merged)
        {
            if (path.Count < 3 || Clipper.Area(path) <= 0) continue;
            IReadOnlyList<TepPoint2> contour = CleanOuterContour(ToPoints(path));
            if (contour.Count < 3) continue;
            PathD? cleaned = ToPath(contour);
            if (cleaned is not null) outerPaths.Add(cleaned);
        }

        if (outerPaths.Count == 0) return outerPaths;

        try
        {
            return Clipper.Union(outerPaths, FillRule.NonZero);
        }
        catch (Exception)
        {
            return outerPaths;
        }
    }

    private static bool RemoveConsecutiveDuplicates(List<TepPoint2> ring)
    {
        var removed = false;
        for (var index = ring.Count - 1; index > 0; index--)
        {
            if (Distance(ring[index], ring[index - 1]) > CleanToleranceMeters) continue;
            ring.RemoveAt(index);
            removed = true;
        }

        if (ring.Count > 1 && Distance(ring[0], ring[ring.Count - 1]) <= CleanToleranceMeters)
        {
            ring.RemoveAt(ring.Count - 1);
            removed = true;
        }

        return removed;
    }

    private static bool RemoveCollinearPoints(List<TepPoint2> ring)
    {
        if (ring.Count <= 3) return false;

        for (var index = 0; index < ring.Count; index++)
        {
            TepPoint2 previous = ring[(index - 1 + ring.Count) % ring.Count];
            TepPoint2 current = ring[index];
            TepPoint2 next = ring[(index + 1) % ring.Count];

            double baseLength = Distance(previous, next);
            if (baseLength <= CleanToleranceMeters) continue;

            double cross = (current.X - previous.X) * (next.Y - previous.Y) - (current.Y - previous.Y) * (next.X - previous.X);
            if (Math.Abs(cross) / baseLength > CleanToleranceMeters) continue;

            // Убираем только вершину, которая лежит между соседями на прямой (развёрнутый угол);
            // вершины-«выступы» не трогаем, чтобы не изменить геометрию контура.
            double dot = (current.X - previous.X) * (next.X - current.X) + (current.Y - previous.Y) * (next.Y - current.Y);
            if (dot <= 0) continue;

            ring.RemoveAt(index);
            return true;
        }

        return false;
    }

    private static double Distance(TepPoint2 first, TepPoint2 second)
    {
        double dx = first.X - second.X;
        double dy = first.Y - second.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double SignedArea(IReadOnlyList<TepPoint2> ring)
    {
        double sum = 0;
        for (var index = 0; index < ring.Count; index++)
        {
            TepPoint2 current = ring[index];
            TepPoint2 next = ring[(index + 1) % ring.Count];
            sum += current.X * next.Y - next.X * current.Y;
        }

        return sum / 2.0;
    }

    private static double Perimeter(IReadOnlyList<TepPoint2> ring)
    {
        double sum = 0;
        for (var index = 0; index < ring.Count; index++) sum += Distance(ring[index], ring[(index + 1) % ring.Count]);
        return sum;
    }

    private static PathD? ToPath(IReadOnlyList<TepPoint2> polygon)
    {
        if (polygon.Count < 3) return null;

        var path = new PathD(polygon.Count);
        foreach (TepPoint2 point in polygon)
        {
            if (double.IsNaN(point.X) || double.IsNaN(point.Y) || double.IsInfinity(point.X) || double.IsInfinity(point.Y))
                return null;
            path.Add(new PointD(point.X, point.Y));
        }

        // Убираем повторяющуюся замыкающую точку и подряд идущие дубликаты.
        if (path.Count > 1 && SamePoint(path[0], path[path.Count - 1])) path.RemoveAt(path.Count - 1);
        var cleaned = new PathD(path.Count);
        foreach (PointD point in path)
        {
            if (cleaned.Count > 0 && SamePoint(cleaned[cleaned.Count - 1], point)) continue;
            cleaned.Add(point);
        }

        if (cleaned.Count < 3) return null;

        // Внешние полигоны — против часовой стрелки, иначе NonZero-заливка может «вычесть» их.
        if (SignedArea(cleaned) < 0) cleaned.Reverse();
        return cleaned;
    }

    private static IReadOnlyList<TepPoint2> ToPoints(PathD path)
    {
        var points = new List<TepPoint2>(path.Count);
        foreach (PointD point in path) points.Add(new TepPoint2(point.x, point.y));
        return points;
    }

    private static bool SamePoint(PointD a, PointD b) => Math.Abs(a.x - b.x) < 1e-9 && Math.Abs(a.y - b.y) < 1e-9;

    private static double SignedArea(PathD path)
    {
        double sum = 0;
        for (var index = 0; index < path.Count; index++)
        {
            PointD current = path[index];
            PointD next = path[(index + 1) % path.Count];
            sum += current.x * next.y - next.x * current.y;
        }

        return sum / 2.0;
    }
}
