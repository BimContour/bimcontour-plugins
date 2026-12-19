using System;
using System.Collections.Generic;
using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Core.Geometry;

/// <summary>
///     Упрощение контура плиты в плане алгоритмом Рамера–Дугласа–Пикера (RDP): убирает лишние вершины
///     на прямых участках и мелкие изломы тесселированных дуг, из-за которых проверочная стена по
///     контуру дробится на десятки коротких участков.
/// </summary>
/// <remarks>
///     <para>
///         Контур плиты из связи записывается в снимок модели тесселированной полилинией: дуги разбиты
///         на короткие отрезки, а грани плиты после логических операций Revit отдают лишние вершины на
///         прямых (например, у плиты ПЧ 39 рёбер, из которых реальных прямых участков 11, остальные —
///         вершины на одной прямой). Проверочная стена строится на каждый участок контура, поэтому без
///         упрощения она выглядит «ломаной» цепочкой из коротких стен. Упрощение склеивает такие
///         вершины, не меняя форму контура: соседние отрезки на одной прямой дают ровно тот же периметр,
///         а тесселированная дуга заменяется ломаной с отклонением не больше допуска.
///     </para>
///     <para>
///         Вход — замкнутый контур в представлении Core: точки в порядке обхода, последняя точка
///         НЕ дублирует первую (как у контуров <see cref="TepContourUnion" />); если дубль всё же
///         передан, он убирается. RDP для кольца выполняется по двум цепочкам между двумя самыми
///         удалёнными точками кольца — так первая точка контура не фиксируется как произвольная
///         вершина. После RDP дополнительно убираются вершины, лежащие точно на прямой между соседними
///         (числовой допуск <see cref="CollinearToleranceMeters" />): стартовые точки цепочек не должны
///         оставлять лишних вершин на прямых участках.
///     </para>
///     <para>
///         Допуск <c>toleranceMeters</c> — максимальное отклонение убранной вершины от прямой между
///         оставленными соседями, м. Для контуров проверочных стен он малый (единицы миллиметров):
///         снимает шум тесселяции, но не съедает реальные углы плиты. Результат — новый список;
///         исходный список не изменяется.
///     </para>
/// </remarks>
public static class TepPolygonSimplify
{
    /// <summary>Допуск совпадения точек, м: точки ближе считаются одной (подряд идущие дубли убираются).</summary>
    private const double PointToleranceMeters = 1e-9;

    /// <summary>
    ///     Допуск чистки вершин на прямых после RDP, м (0,001 мм): только числовой шум координат,
    ///     а не геометрия — так убираются стартовые вершины цепочек, попавшие на прямой участок.
    /// </summary>
    private const double CollinearToleranceMeters = 1e-6;

    /// <summary>
    ///     Упрощает контур плиты в плане: убирает вершины, отклонение которых от прямой между
    ///     оставленными соседями не больше <paramref name="toleranceMeters" />.
    /// </summary>
    /// <param name="points">
    ///     Точки контура в порядке обхода, м; замкнутое кольцо без повторяющейся замыкающей точки
    ///     (представление Core, как у <see cref="TepContourUnion" />). Дубль замыкающей точки, подряд
    ///     идущие дубли и нечисловые точки допускаются — они убираются. Список не изменяется.
    /// </param>
    /// <param name="toleranceMeters">
    ///     Допуск упрощения, м: максимальное отклонение убранной вершины от прямой между оставленными
    ///     соседями. Для контуров проверочных стен — единицы миллиметров.
    /// </param>
    /// <returns>
    ///     Новый список упрощённого контура. Если упрощать нечего (меньше трёх точек, допуск
    ///     не положительный или не конечный, после чистки осталось меньше трёх точек) — копия исходного
    ///     списка. Если RDP выродил контур в две точки (слишком большой допуск или вырожденная
    ///     геометрия) — очищенный контур без упрощения, чтобы не отдавать меньше трёх точек.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="points" /> — <see langword="null" />.</exception>
    public static IReadOnlyList<TepPoint2> Simplify(IReadOnlyList<TepPoint2> points, double toleranceMeters)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));

        var source = new List<TepPoint2>(points);
        if (points.Count < 3 || !IsPositiveFinite(toleranceMeters)) return source;

        List<TepPoint2> ring = CleanRing(points);
        if (ring.Count < 3) return source;

        List<TepPoint2> simplified = SimplifyRing(ring, toleranceMeters);

        // Отдавать две точки вместо контура нельзя: проверочная стена строится по участкам кольца.
        return simplified.Count >= 3 ? simplified : ring;
    }

    /// <summary>
    ///     Копирует кольцо, убирая нечисловые точки, подряд идущие дубли и повтор замыкающей точки.
    /// </summary>
    private static List<TepPoint2> CleanRing(IReadOnlyList<TepPoint2> points)
    {
        var ring = new List<TepPoint2>(points.Count);
        foreach (TepPoint2 point in points)
        {
            if (!IsFinite(point)) continue;
            if (ring.Count > 0 && SamePoint(ring[ring.Count - 1], point)) continue;
            ring.Add(point);
        }

        if (ring.Count > 1 && SamePoint(ring[0], ring[ring.Count - 1])) ring.RemoveAt(ring.Count - 1);
        return ring;
    }

    /// <summary>
    ///     RDP по замкнутому кольцу: кольцо разбивается на две цепочки между двумя самыми удалёнными
    ///     точками, каждая упрощается отдельно, после чего убираются вершины на прямых между соседями.
    /// </summary>
    private static List<TepPoint2> SimplifyRing(List<TepPoint2> ring, double toleranceMeters)
    {
        int anchor = 0;
        int opposite = FarthestIndex(ring, anchor);
        var keep = new bool[ring.Count];
        keep[anchor] = true;
        keep[opposite] = true;

        var firstChain = new List<int>(opposite - anchor + 1);
        for (var index = anchor; index <= opposite; index++) firstChain.Add(index);
        SimplifyChain(ring, firstChain, toleranceMeters, keep);

        // Вторая цепочка идёт по кольцу через замыкание: от противоположной точки до стартовой.
        var secondChain = new List<int>(ring.Count - opposite + anchor + 1);
        for (var index = opposite; index < ring.Count; index++) secondChain.Add(index);
        for (var index = 0; index <= anchor; index++) secondChain.Add(index);
        SimplifyChain(ring, secondChain, toleranceMeters, keep);

        var result = new List<TepPoint2>(ring.Count);
        for (var index = 0; index < ring.Count; index++)
        {
            if (keep[index]) result.Add(ring[index]);
        }

        RemoveCollinearPoints(result);
        return result;
    }

    /// <summary>Номер самой удалённой от <paramref name="from" /> точки кольца.</summary>
    private static int FarthestIndex(List<TepPoint2> ring, int from)
    {
        var farthest = from;
        var bestDistance = -1.0;
        for (var index = 0; index < ring.Count; index++)
        {
            double distance = DistanceSquared(ring[from], ring[index]);
            if (distance <= bestDistance) continue;

            bestDistance = distance;
            farthest = index;
        }

        return farthest;
    }

    /// <summary>
    ///     RDP открытой цепочки, заданной номерами точек кольца: помечает сохраняемые точки в
    ///     <paramref name="keep" />. Начало и конец цепочки уже сохранены вызывающим кодом.
    /// </summary>
    private static void SimplifyChain(
        List<TepPoint2> ring,
        List<int> chain,
        double toleranceMeters,
        bool[] keep)
    {
        var pending = new Stack<(int First, int Last)>();
        pending.Push((0, chain.Count - 1));
        while (pending.Count > 0)
        {
            (int first, int last) = pending.Pop();
            if (last - first < 2) continue;

            TepPoint2 start = ring[chain[first]];
            TepPoint2 end = ring[chain[last]];
            var splitAt = -1;
            var maxDistance = -1.0;
            for (var position = first + 1; position < last; position++)
            {
                double distance = DistanceToSegment(ring[chain[position]], start, end);
                if (distance <= maxDistance) continue;

                maxDistance = distance;
                splitAt = position;
            }

            if (splitAt < 0 || maxDistance <= toleranceMeters) continue;

            keep[chain[splitAt]] = true;
            pending.Push((first, splitAt));
            pending.Push((splitAt, last));
        }
    }

    /// <summary>
    ///     Убирает вершины, лежащие на прямой между соседями (в пределах числового допуска): после RDP
    ///     такими могут остаться стартовые точки цепочек, попавшие на прямой участок контура.
    /// </summary>
    private static void RemoveCollinearPoints(List<TepPoint2> ring)
    {
        var index = 0;
        while (ring.Count > 3 && index < ring.Count)
        {
            TepPoint2 previous = ring[(index - 1 + ring.Count) % ring.Count];
            TepPoint2 current = ring[index];
            TepPoint2 next = ring[(index + 1) % ring.Count];
            if (DistanceToSegment(current, previous, next) > CollinearToleranceMeters)
            {
                index++;
                continue;
            }

            ring.RemoveAt(index);
            if (index >= ring.Count) index = 0;
        }
    }

    /// <summary>Квадрат расстояния между точками, м².</summary>
    private static double DistanceSquared(TepPoint2 first, TepPoint2 second)
    {
        double dx = first.X - second.X;
        double dy = first.Y - second.Y;
        return dx * dx + dy * dy;
    }

    /// <summary>Расстояние от точки до отрезка, м (вырожденный отрезок — до его начала).</summary>
    private static double DistanceToSegment(TepPoint2 point, TepPoint2 start, TepPoint2 end)
    {
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        double lengthSquared = dx * dx + dy * dy;
        if (lengthSquared <= 0) return Math.Sqrt(DistanceSquared(point, start));

        double projection = ((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared;
        if (projection <= 0) return Math.Sqrt(DistanceSquared(point, start));
        if (projection >= 1) return Math.Sqrt(DistanceSquared(point, end));

        double closestX = start.X + projection * dx;
        double closestY = start.Y + projection * dy;
        double offsetX = point.X - closestX;
        double offsetY = point.Y - closestY;
        return Math.Sqrt(offsetX * offsetX + offsetY * offsetY);
    }

    private static bool SamePoint(TepPoint2 first, TepPoint2 second) =>
        DistanceSquared(first, second) <= PointToleranceMeters * PointToleranceMeters;

    private static bool IsFinite(TepPoint2 point) =>
        !double.IsNaN(point.X) && !double.IsNaN(point.Y) && !double.IsInfinity(point.X) && !double.IsInfinity(point.Y);

    private static bool IsPositiveFinite(double value) => value > 0 && !double.IsInfinity(value);
}
