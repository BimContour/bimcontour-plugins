using System;
using System.Collections.Generic;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Чистка внешнего контура и разрешение самопересечений на примерах контуров, которые Revit
///     не принимал при создании проверочного перекрытия.
/// </summary>
public sealed class TepContourCleanTests
{
    /// <summary>
    ///     Отклонённый Revit контур: Clipper2 выдал его с самокасанием и самопересечением —
    ///     из-за этого «curve loops cannot compose a valid boundary».
    /// </summary>
    private static readonly TepPoint2[] RejectedContour =
    {
        P(138.71, 30.13), P(137, 30.42), P(137.04, 30.64), P(137.38, 30.59), P(137.39, 30.67),
        P(137.42, 30.83), P(137.45, 30.83), P(137.47, 30.97), P(137.57, 30.96), P(137.53, 30.7),
        P(137.56, 30.69), P(137.6, 30.95), P(139.71, 30.59), P(139.76, 30.88), P(137.66, 31.24),
        P(137.71, 31.51), P(137.68, 31.52), P(137.63, 31.25), P(137.52, 31.27), P(137.53, 31.3),
        P(137.55, 31.42), P(137.52, 31.42), P(137.57, 31.67), P(137.42, 31.7), P(137.41, 31.69),
        P(137.23, 31.73), P(137.27, 31.94), P(138.98, 31.65), P(138.98, 31.68), P(137.28, 31.97),
        P(137.29, 32.02), P(137.14, 32.05), P(137.06, 31.61), P(137.21, 31.58), P(137.39, 31.55),
        P(137.37, 31.45), P(137.31, 31.47), P(137.28, 31.32), P(137.37, 31.3), P(137.37, 31.29),
        P(137.19, 31.33), P(137.13, 31.04), P(137.29, 31), P(137.32, 31), P(137.3, 31.01),
        P(137.29, 31), P(137.23, 31.02), P(137.2, 30.88), P(137.27, 30.86), P(137.25, 30.76),
        P(137.06, 30.79), P(137.07, 30.8), P(136.92, 30.82), P(136.85, 30.38), P(136.99, 30.36),
        P(136.99, 30.39), P(138.71, 30.1)
    };

    /// <summary>
    ///     Контур, касающийся сам себя вершиной: одна точка встречается дважды.
    /// </summary>
    private static readonly TepPoint2[] RejectedContourWithSelfTouchingVertex =
    {
        P(68.28, 19.77), P(57.13, 23.83), P(57.120000000000005, 23.82), P(56.88, 23.92), P(56.58, 24.05),
        P(56.29, 24.19), P(55.71, 24.51), P(55.43, 24.68), P(55.16, 24.87), P(54.9, 25.06), P(54.64, 25.26),
        P(54.39, 25.48), P(54.15, 25.7), P(53.92, 25.93), P(53.82, 26.02), P(54.06, 25.86), P(54.33, 25.69),
        P(54.6, 25.53), P(54.870000000000005, 25.39), P(55.15, 25.25), P(55.44, 25.13), P(55.75, 25.01),
        P(57.01, 24.55), P(66.64, 20.92), P(66.74, 21.19), P(57.01, 24.55), P(57.02, 24.57), P(57, 24.57),
        P(57.01, 24.6), P(57.03, 24.6), P(57.07, 24.71), P(57.05, 24.72), P(57.05, 24.71), P(56.99, 24.73),
        P(56.75, 24.84), P(56.51, 24.96), P(56.47, 24.97), P(56.44, 24.99), P(56.16, 25.15), P(55.89, 25.31),
        P(55.63, 25.49), P(55.38, 25.67), P(55.13, 25.87), P(54.89, 26.07), P(54.43, 26.51), P(54.22, 26.74),
        P(54.02, 26.98), P(53.82, 27.23), P(53.46, 27.75), P(53.3, 28.02), P(53.15, 28.3), P(53.01, 28.58),
        P(52.88, 28.87), P(52.76, 29.16), P(52.65, 29.45), P(52.56, 29.76), P(52.47, 30.06), P(52.4, 30.37),
        P(52.3, 30.99), P(52.27, 31.3), P(52.25, 31.62), P(52.24, 31.93), P(52.24, 32.25), P(52.26, 32.56),
        P(52.29, 32.88), P(52.33, 33.19), P(52.39, 33.5), P(52.46, 33.81), P(52.54, 34.11), P(52.63, 34.42),
        P(52.73, 34.71), P(52.85, 35.01), P(52.97, 35.300000000000004), P(53.11, 35.58), P(53.26, 35.86),
        P(53.42, 36.13), P(53.59, 36.39), P(53.77, 36.65), P(54.17, 37.15), P(54.38, 37.38), P(54.6, 37.61),
        P(54.83, 37.82), P(55.07, 38.03), P(55.31, 38.23), P(55.83, 38.59), P(56.09, 38.76),
        P(56.370000000000005, 38.92), P(56.65, 39.06), P(56.93, 39.19), P(57.23, 39.32), P(57.52, 39.43),
        P(57.82, 39.53), P(58.120000000000005, 39.61), P(58.43, 39.69), P(58.74, 39.75), P(59.05, 39.8),
        P(59.13, 39.81), P(59.29, 39.81), P(59.49, 39.83), P(59.68, 39.84), P(59.72, 39.84), P(59.72, 39.83),
        P(59.74, 39.83), P(59.74, 39.97), P(59.73, 39.97), P(59.73, 40), P(59.74, 40), P(59.74, 40.02),
        P(58.370000000000005, 40.02), P(58.370000000000005, 40.01), P(58.07, 40.01), P(57.75, 40), P(57.13, 39.92),
        P(56.83, 39.86), P(56.52, 39.79), P(56.23, 39.71), P(56.36, 39.78), P(56.66, 39.92), P(56.96, 40.05),
        P(57.27, 40.16), P(57.89, 40.36), P(58.21, 40.44), P(58.85, 40.56), P(59.18, 40.6), P(59.51, 40.63),
        P(59.83, 40.65), P(60.23, 40.66), P(71.97, 40.66), P(71.97, 40.79), P(60.1, 40.79), P(60.1, 40.78),
        P(59.83, 40.78), P(59.5, 40.76), P(59.16, 40.73), P(58.83, 40.69), P(58.51, 40.63), P(58.18, 40.56),
        P(57.86, 40.48), P(57.54, 40.39), P(57.22, 40.28), P(56.91, 40.17), P(56.6, 40.04), P(56.3, 39.9),
        P(56.01, 39.75), P(55.72, 39.58), P(55.56, 39.48), P(55.33, 39.4), P(55.05, 39.27), P(54.77, 39.13),
        P(54.49, 38.97), P(54.23, 38.81), P(53.97, 38.64), P(53.71, 38.45), P(53.47, 38.26), P(53.23, 38.06),
        P(53, 37.84), P(52.78, 37.62), P(52.57, 37.39), P(52.370000000000005, 37.15), P(52.17, 36.9),
        P(51.99, 36.65), P(51.82, 36.39), P(51.66, 36.12), P(51.51, 35.84), P(51.370000000000005, 35.56),
        P(51.25, 35.28), P(51.13, 34.99), P(51.03, 34.69), P(50.94, 34.39), P(50.86, 34.09), P(50.79, 33.78),
        P(50.73, 33.47), P(50.69, 33.160000000000004), P(50.66, 32.85), P(50.65, 32.54), P(50.64, 32.22),
        P(50.65, 31.91), P(50.67, 31.6), P(50.75, 30.98), P(50.81, 30.67), P(50.88, 30.37), P(50.97, 30.06),
        P(51.06, 29.77), P(51.17, 29.47), P(51.29, 29.18), P(51.42, 28.9), P(51.57, 28.62), P(51.72, 28.35),
        P(51.88, 28.08), P(52.06, 27.82), P(52.24, 27.57), P(52.44, 27.32), P(52.86, 26.86), P(53.08, 26.64),
        P(53.26, 26.48), P(53.38, 26.33), P(53.6, 26.08), P(53.82, 25.84), P(54.06, 25.6), P(54.3, 25.38),
        P(54.56, 25.16), P(54.82, 24.96), P(55.09, 24.76), P(55.36, 24.57), P(55.64, 24.4), P(55.93, 24.23),
        P(56.23, 24.08), P(56.83, 23.8), P(57.2, 23.66), P(68.24, 19.65)
    };

    private static TepPoint2 P(double x, double y) => new(x, y);

    [Test]
    public async Task CleanOuterContour_RemovesDuplicateClosingPointAndCollinearVertices()
    {
        // Прямоугольник с вершиной на прямой и повторяющейся замыкающей точкой: чистка не меняет
        // геометрию, поэтому площадь остаётся 100 м².
        var polygon = new[]
        {
            P(0, 0), P(5, 0), P(10, 0), P(10, 10), P(0, 10), P(0, 0)
        };

        IReadOnlyList<TepPoint2> cleaned = TepContourUnion.CleanOuterContour(polygon);

        await Assert.That(cleaned.Count).IsEqualTo(4);
        await Assert.That(Math.Abs(Area(cleaned) - 100.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task CleanOuterContour_KeepsContourWithoutDefects()
    {
        var polygon = new[] { P(0, 0), P(10, 0), P(10, 10), P(0, 10) };

        IReadOnlyList<TepPoint2> cleaned = TepContourUnion.CleanOuterContour(polygon);

        await Assert.That(cleaned.Count).IsEqualTo(4);
        await Assert.That(Math.Abs(Area(cleaned) - 100.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task Union_ResolvesRejectedSelfTouchingContourIntoSimpleBoundary()
    {
        TepContourUnionResult result = TepContourUnion.Union(new[] { RejectedContour }, 0, 1);

        await Assert.That(result.OuterContourCount).IsGreaterThanOrEqualTo(1);
        var totalArea = 0.0;
        foreach (IReadOnlyList<TepPoint2> contour in result.OuterContours)
        {
            await Assert.That(contour.Count).IsGreaterThanOrEqualTo(3);
            await Assert.That(HasRepeatedVertices(contour)).IsFalse();
            await Assert.That(HasSelfIntersection(contour)).IsFalse();
            totalArea += Area(contour);
        }

        // Площадь контура та же, что у отклонённого полигона (≈1,233 м²): чистка не удаляет куски.
        await Assert.That(Math.Abs(totalArea - 1.233)).IsLessThan(0.01);
    }

    [Test]
    public async Task Union_ReturnsSimpleContoursForRegularPolygons()
    {
        var polygons = new List<IReadOnlyList<TepPoint2>>
        {
            PolygonFactory.Rect(0, 0, 10, 10),
            PolygonFactory.Rect(5, 0, 10, 10)
        };

        TepContourUnionResult result = TepContourUnion.Union(polygons, 0, 1);

        await Assert.That(result.OuterContourCount).IsEqualTo(1);
        foreach (IReadOnlyList<TepPoint2> contour in result.OuterContours)
        {
            await Assert.That(HasRepeatedVertices(contour)).IsFalse();
            await Assert.That(HasSelfIntersection(contour)).IsFalse();
        }

        await Assert.That(Math.Abs(result.AreaSquareMeters - 150.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task SplitRepeatedVertices_SplitsSelfTouchingRingIntoSimpleLoops()
    {
        // «Восьмёрка»: вершина (0, 0) встречается дважды — два квадрата 4×4, касающиеся углом.
        var ring = new[]
        {
            P(0, 0), P(4, 0), P(4, 4), P(0, 4), P(0, 0), P(0, -4), P(-4, -4), P(-4, 0)
        };

        IReadOnlyList<IReadOnlyList<TepPoint2>> loops = TepContourUnion.SplitRepeatedVertices(ring);

        await Assert.That(loops.Count).IsEqualTo(2);
        var totalArea = 0.0;
        foreach (IReadOnlyList<TepPoint2> loop in loops)
        {
            await Assert.That(HasRepeatedVertices(loop)).IsFalse();
            await Assert.That(HasSelfIntersection(loop)).IsFalse();
            totalArea += Area(loop);
        }

        await Assert.That(Math.Abs(totalArea - 32.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task SplitRepeatedVertices_KeepsSimpleContourAsSingleLoop()
    {
        var ring = new[] { P(0, 0), P(10, 0), P(10, 10), P(0, 10) };

        IReadOnlyList<IReadOnlyList<TepPoint2>> loops = TepContourUnion.SplitRepeatedVertices(ring);

        await Assert.That(loops.Count).IsEqualTo(1);
        await Assert.That(loops[0].Count).IsEqualTo(4);
    }

    [Test]
    public async Task Union_SplitsSelfTouchingVertexIntoSimpleContours()
    {
        // Union обязан вернуть простые петли с той же суммарной площадью.
        TepContourUnionResult result = TepContourUnion.Union(new[] { RejectedContourWithSelfTouchingVertex }, 0, 1);

        await Assert.That(result.OuterContourCount).IsEqualTo(2);
        foreach (IReadOnlyList<TepPoint2> contour in result.OuterContours)
        {
            await Assert.That(HasRepeatedVertices(contour)).IsFalse();
            await Assert.That(HasSelfIntersection(contour)).IsFalse();
        }

        await Assert.That(Math.Abs(result.AreaSquareMeters - 29.8345)).IsLessThan(0.01);
    }

    private static double Area(IReadOnlyList<TepPoint2> ring)
    {
        double sum = 0;
        for (var index = 0; index < ring.Count; index++)
        {
            TepPoint2 current = ring[index];
            TepPoint2 next = ring[(index + 1) % ring.Count];
            sum += current.X * next.Y - next.X * current.Y;
        }

        return Math.Abs(sum / 2.0);
    }

    private static bool HasRepeatedVertices(IReadOnlyList<TepPoint2> ring)
    {
        for (var first = 0; first < ring.Count; first++)
            for (var second = first + 1; second < ring.Count; second++)
            {
                double dx = ring[first].X - ring[second].X;
                double dy = ring[first].Y - ring[second].Y;
                if (Math.Sqrt(dx * dx + dy * dy) < 1e-6) return true;
            }

        return false;
    }

    private static bool HasSelfIntersection(IReadOnlyList<TepPoint2> ring)
    {
        int count = ring.Count;
        for (var first = 0; first < count; first++)
        {
            TepPoint2 a1 = ring[first];
            TepPoint2 a2 = ring[(first + 1) % count];
            for (var second = first + 1; second < count; second++)
            {
                if (second == (first + 1) % count || (second + 1) % count == first) continue;
                TepPoint2 b1 = ring[second];
                TepPoint2 b2 = ring[(second + 1) % count];
                if (Cross(a1, a2, b1) * Cross(a1, a2, b2) < 0
                    && Cross(b1, b2, a1) * Cross(b1, b2, a2) < 0)
                    return true;
            }
        }

        return false;
    }

    private static double Cross(TepPoint2 from, TepPoint2 to, TepPoint2 point) =>
        (to.X - from.X) * (point.Y - from.Y) - (to.Y - from.Y) * (point.X - from.X);
}
