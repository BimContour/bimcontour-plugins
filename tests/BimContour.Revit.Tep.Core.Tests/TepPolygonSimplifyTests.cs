using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Упрощение контура плиты (RDP): лишние вершины на прямых и тесселяция дуг убираются, а реальные
///     углы контура сохраняются.
/// </summary>
public sealed class TepPolygonSimplifyTests
{
    private const double Tolerance = 0.01;

    [Test]
    public async Task Simplify_RectangleWithExtraPoints_ReturnsFourCorners()
    {
        var points = new List<TepPoint2>
        {
            new(0, 0),
            new(5, 0),
            new(10, 0),
            new(10, 2.5),
            new(10, 5),
            new(5, 5),
            new(0, 5),
            new(0, 2.5)
        };

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, Tolerance);

        await Assert.That(simplified.Count).IsEqualTo(4);
        await AssertHasPoint(simplified, 0, 0);
        await AssertHasPoint(simplified, 10, 0);
        await AssertHasPoint(simplified, 10, 5);
        await AssertHasPoint(simplified, 0, 5);
        // Склейка вершин на прямых не меняет периметр контура.
        await Assert.That(Math.Abs(Perimeter(simplified) - Perimeter(points))).IsLessThan(1e-9);
    }

    [Test]
    public async Task Simplify_RectangleStartedMidEdge_RemovesSpuriousStartVertex()
    {
        // Контур начинается в середине нижней стороны: стартовая вершина RDP не должна остаться
        // лишней вершиной на прямой.
        var points = new List<TepPoint2>
        {
            new(5, 0),
            new(10, 0),
            new(10, 5),
            new(0, 5),
            new(0, 0)
        };

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, Tolerance);

        await Assert.That(simplified.Count).IsEqualTo(4);
        await AssertHasPoint(simplified, 10, 0);
        await AssertHasPoint(simplified, 10, 5);
        await AssertHasPoint(simplified, 0, 5);
        await AssertHasPoint(simplified, 0, 0);
    }

    [Test]
    public async Task Simplify_DenseTessellatedCircle_IsSimplifiedAndKeepsPerimeter()
    {
        // 720 точек окружности радиусом 10 м — плотная тесселяция дуги, как у плиты из связи:
        // при допуске 10 мм остаются единицы процентов точек, а периметр/площадь не меняются заметно.
        List<TepPoint2> points = Circle(radius: 10, count: 720);

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, Tolerance);

        await Assert.That(simplified.Count).IsLessThan(200);
        await Assert.That(simplified.Count).IsGreaterThanOrEqualTo(64);
        await AssertRelativeDifference(simplified, points, Perimeter, 0.01);
        await AssertRelativeDifference(simplified, points, Area, 0.01);
    }

    [Test]
    public async Task Simplify_CirclePolyline_IsSimplifiedAndKeepsPerimeter()
    {
        // 64 точки радиусом 10 м (шаг тесселяции ~1 м): допуск 50 мм больше отклонения вершины
        // от хорды соседей (48 мм), поэтому окружность прореживается вдвое, периметр — в пределах 2%.
        List<TepPoint2> points = Circle(radius: 10, count: 64);

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, 0.05);

        await Assert.That(simplified.Count).IsLessThan(48);
        await Assert.That(simplified.Count).IsGreaterThanOrEqualTo(16);
        await AssertRelativeDifference(simplified, points, Perimeter, 0.02);
        await AssertRelativeDifference(simplified, points, Area, 0.02);
    }

    [Test]
    public async Task Simplify_ToleranceSmallerThanTessellationDeviation_KeepsVertices()
    {
        // 64 точки радиусом 10 м при допуске 10 мм: отклонение вершины от хорды соседей — 48 мм,
        // то есть больше допуска, и ни одна вершина убираться не должна (форма не «съедается»).
        List<TepPoint2> points = Circle(radius: 10, count: 64);

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, Tolerance);

        await Assert.That(simplified.Count).IsEqualTo(points.Count);
    }

    [Test]
    public async Task Simplify_ContourWithManyCollinearVertices_KeepsRealSegments()
    {
        // Живой случай плиты из связи: грань отдаёт 39 рёбер на 11 реальных прямых участков —
        // вершины на прямых от логических операций Revit. Упрощение должно вернуть ровно реальные
        // углы и не изменить периметр (склейка коллинеарных участков длину не меняет).
        var corners = new List<TepPoint2>
        {
            new(0, 0),
            new(40, 0),
            new(40, 10),
            new(30, 10),
            new(30, 20),
            new(20, 20),
            new(20, 10),
            new(10, 10),
            new(10, 20),
            new(0, 20)
        };
        List<TepPoint2> points = SubdivideEdges(corners);

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, Tolerance);

        await Assert.That(points.Count).IsGreaterThan(20);
        await Assert.That(simplified.Count).IsEqualTo(corners.Count);
        await Assert.That(Math.Abs(Perimeter(simplified) - Perimeter(points))).IsLessThan(1e-9);
        foreach (TepPoint2 corner in corners) await Assert.That(simplified.Any(point => Close(point, corner))).IsTrue();
    }

    [Test]
    public async Task Simplify_RealCorner_IsPreserved()
    {
        // Пятиугольник с настоящим изломом-пиком (5; 4) и лишними точками на прямых участках:
        // упрощение оставляет реальные углы и не съедает пик.
        var points = new List<TepPoint2>
        {
            new(0, 0),
            new(2.5, 0),
            new(5, 0),
            new(7.5, 0),
            new(10, 0),
            new(10, 1),
            new(10, 2),
            new(7.5, 3),
            new(5, 4),
            new(2.5, 3),
            new(0, 2),
            new(0, 1)
        };

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, Tolerance);

        await Assert.That(simplified.Count).IsEqualTo(5);
        await AssertHasPoint(simplified, 5, 4);
        await AssertHasPoint(simplified, 10, 2);
        await Assert.That(simplified.Any(point => Close(point, 7.5, 3))).IsFalse();
    }

    [Test]
    public async Task Simplify_NonPositiveTolerance_ReturnsInputCopy()
    {
        var points = new List<TepPoint2>
        {
            new(0, 0),
            new(5, 0),
            new(10, 0),
            new(10, 5),
            new(0, 5)
        };

        foreach (double tolerance in new[] { 0.0, -1.0 })
        {
            IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, tolerance);

            await Assert.That(simplified.Count).IsEqualTo(points.Count);
            await AssertSamePoints(simplified, points);
            await Assert.That(ReferenceEquals(simplified, points)).IsFalse();
        }
    }

    [Test]
    public async Task Simplify_LessThanThreePoints_ReturnsInputCopy()
    {
        var empty = new List<TepPoint2>();
        var one = new List<TepPoint2> { new(1, 2) };
        var two = new List<TepPoint2> { new(0, 0), new(10, 0) };

        IReadOnlyList<TepPoint2> emptyResult = TepPolygonSimplify.Simplify(empty, Tolerance);
        IReadOnlyList<TepPoint2> oneResult = TepPolygonSimplify.Simplify(one, Tolerance);
        IReadOnlyList<TepPoint2> twoResult = TepPolygonSimplify.Simplify(two, Tolerance);

        await Assert.That(emptyResult.Count).IsEqualTo(0);
        await Assert.That(oneResult.Count).IsEqualTo(1);
        await AssertSamePoints(oneResult, one);
        await AssertSamePoints(twoResult, two);
    }

    [Test]
    public async Task Simplify_DuplicatePoints_AreRemoved()
    {
        // Подряд идущие дубли и повтор замыкающей точки убираются, форма (прямоугольник) не меняется.
        var points = new List<TepPoint2>
        {
            new(0, 0),
            new(0, 0),
            new(10, 0),
            new(10, 0),
            new(10, 5),
            new(0, 5),
            new(0, 5),
            new(0, 0)
        };

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, Tolerance);

        await Assert.That(simplified.Count).IsEqualTo(4);
        await Assert.That(Close(simplified[0], simplified[simplified.Count - 1])).IsFalse();
    }

    [Test]
    public async Task Simplify_DoesNotMutateInput()
    {
        var points = new List<TepPoint2>
        {
            new(0, 0),
            new(5, 0),
            new(10, 0),
            new(10, 5),
            new(0, 5)
        };
        var snapshot = points.ToList();

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, Tolerance);

        await Assert.That(ReferenceEquals(simplified, points)).IsFalse();
        await AssertSamePoints(points, snapshot);
    }

    [Test]
    public async Task Simplify_DegenerateContour_DoesNotCollapseBelowThree()
    {
        // Все точки в одном месте: упрощать нечего, но контур из трёх и более точек не схлопывается.
        var collapsed = new List<TepPoint2> { new(5, 5), new(5, 5), new(5, 5), new(5, 5) };
        IReadOnlyList<TepPoint2> collapsedResult = TepPolygonSimplify.Simplify(collapsed, Tolerance);
        await Assert.That(collapsedResult.Count).IsGreaterThanOrEqualTo(3);

        // Слишком большой допуск тоже не должен оставить две точки от прямоугольника.
        var rectangle = new List<TepPoint2> { new(0, 0), new(10, 0), new(10, 5), new(0, 5) };
        IReadOnlyList<TepPoint2> hugeToleranceResult = TepPolygonSimplify.Simplify(rectangle, 1000);
        await Assert.That(hugeToleranceResult.Count).IsGreaterThanOrEqualTo(3);
    }

    [Test]
    public async Task Simplify_NonFinitePoints_AreDropped()
    {
        var points = new List<TepPoint2>
        {
            new(0, 0),
            new(5, 0),
            new(double.NaN, double.NaN),
            new(10, 0),
            new(10, 5),
            new(0, 5),
            new(0, 2.5)
        };

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(points, Tolerance);

        await Assert.That(simplified.Count).IsEqualTo(4);
        await Assert.That(simplified.All(point => !double.IsNaN(point.X) && !double.IsNaN(point.Y))).IsTrue();
    }

    [Test]
    public async Task Simplify_NullPoints_Throws()
    {
        await Assert.That(() => TepPolygonSimplify.Simplify(null!, Tolerance)).Throws<ArgumentNullException>();
    }

    /// <summary>Точки окружности радиусом <paramref name="radius" /> в порядке обхода (без дубля замыкания).</summary>
    private static List<TepPoint2> Circle(double radius, int count)
    {
        var points = new List<TepPoint2>(count);
        for (var index = 0; index < count; index++)
        {
            double angle = 2 * Math.PI * index / count;
            points.Add(new TepPoint2(radius * Math.Cos(angle), radius * Math.Sin(angle)));
        }

        return points;
    }

    /// <summary>Периметр замкнутого контура, м.</summary>
    private static double Perimeter(IReadOnlyList<TepPoint2> points)
    {
        var perimeter = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            TepPoint2 current = points[index];
            TepPoint2 next = points[(index + 1) % points.Count];
            double dx = next.X - current.X;
            double dy = next.Y - current.Y;
            perimeter += Math.Sqrt(dx * dx + dy * dy);
        }

        return perimeter;
    }

    /// <summary>Площадь замкнутого контура по модулю, м².</summary>
    private static double Area(IReadOnlyList<TepPoint2> points)
    {
        var doubledArea = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            TepPoint2 current = points[index];
            TepPoint2 next = points[(index + 1) % points.Count];
            doubledArea += current.X * next.Y - next.X * current.Y;
        }

        return Math.Abs(doubledArea) / 2;
    }

    /// <summary>Разбивает каждое ребро контура на четыре коллинеарных участка (вершины на прямых).</summary>
    private static List<TepPoint2> SubdivideEdges(IReadOnlyList<TepPoint2> corners)
    {
        var points = new List<TepPoint2>(corners.Count * 4);
        for (var index = 0; index < corners.Count; index++)
        {
            TepPoint2 start = corners[index];
            TepPoint2 end = corners[(index + 1) % corners.Count];
            points.Add(start);
            for (var part = 1; part < 4; part++)
            {
                double fraction = part / 4.0;
                points.Add(new TepPoint2(
                    start.X + (end.X - start.X) * fraction,
                    start.Y + (end.Y - start.Y) * fraction));
            }
        }

        return points;
    }

    private static bool Close(TepPoint2 point, double x, double y) => Close(point, new TepPoint2(x, y));

    private static bool Close(TepPoint2 first, TepPoint2 second) =>
        Math.Abs(first.X - second.X) < 1e-9 && Math.Abs(first.Y - second.Y) < 1e-9;

    private static async Task AssertHasPoint(IReadOnlyList<TepPoint2> points, double x, double y)
    {
        await Assert.That(points.Any(point => Close(point, x, y))).IsTrue();
    }

    private static async Task AssertSamePoints(IReadOnlyList<TepPoint2> actual, IReadOnlyList<TepPoint2> expected)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Count);
        for (var index = 0; index < expected.Count; index++)
        {
            await Assert.That(actual[index].X).IsEqualTo(expected[index].X);
            await Assert.That(actual[index].Y).IsEqualTo(expected[index].Y);
        }
    }

    /// <summary>Относительное отличие контура от исходного по метрике ограничения (не больше <paramref name="limit" />).</summary>
    private static async Task AssertRelativeDifference(
        IReadOnlyList<TepPoint2> simplified,
        IReadOnlyList<TepPoint2> original,
        Func<IReadOnlyList<TepPoint2>, double> measure,
        double limit)
    {
        double originalValue = measure(original);
        double simplifiedValue = measure(simplified);
        await Assert.That(Math.Abs(simplifiedValue - originalValue) / originalValue).IsLessThanOrEqualTo(limit);
    }
}
