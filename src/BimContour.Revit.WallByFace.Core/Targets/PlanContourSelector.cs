using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     Picks one edge per plan contour line of the element. The horizontal contours of a roof repeat in
///     plan: the top contour lies right above the bottom one, and a layered solid repeats the same line
///     at every layer boundary. A profile per edge duplicates the profile, so the whole contour of the
///     element is one edge per plan line — the lowest one, the eave-like edge of that line.
/// </summary>
public static class PlanContourSelector
{
    /// <summary>The quantization grid of the plan signature, in metres: one millimetre.</summary>
    private const double SignatureGridMeters = 0.001;

    /// <summary>The prefix of the plan signature of a closed circle, so it never collides with a line.</summary>
    private const string CirclePrefix = "circle:";

    /// <summary>
    ///     The plan signature of a straight line or an arc: its projected endpoints on the millimetre grid,
    ///     ordered so the direction of the edge does not matter. A closed circle has its endpoints at one
    ///     point, so it uses <see cref="CirclePlanLineKey" /> instead.
    /// </summary>
    /// <param name="startX">The X coordinate of the start point, in metres.</param>
    /// <param name="startY">The Y coordinate of the start point, in metres.</param>
    /// <param name="endX">The X coordinate of the end point, in metres.</param>
    /// <param name="endY">The Y coordinate of the end point, in metres.</param>
    /// <returns>The plan signature of the edge.</returns>
    public static string PlanLineKey(double startX, double startY, double endX, double endY)
    {
        var first = Quantize(startX, startY);
        var second = Quantize(endX, endY);

        return string.CompareOrdinal(first, second) <= 0
            ? first + "|" + second
            : second + "|" + first;
    }

    /// <summary>
    ///     The plan signature of a closed circle — its centre and radius: the circle has no distinct
    ///     endpoints, and the direction and the start point of the read arc are arbitrary, so they cannot
    ///     be part of the signature.
    /// </summary>
    /// <param name="centerX">The X coordinate of the circle centre, in metres.</param>
    /// <param name="centerY">The Y coordinate of the circle centre, in metres.</param>
    /// <param name="radiusMeters">The circle radius, in metres.</param>
    /// <returns>The plan signature of the circle.</returns>
    public static string CirclePlanLineKey(double centerX, double centerY, double radiusMeters) =>
        CirclePrefix + Quantize(centerX) + "," + Quantize(centerY) + "," + Quantize(radiusMeters);

    /// <summary>
    ///     Returns the indices of the edges that stay in the plan contour: for every plan line one edge
    ///     remains, the one with the lowest elevation; the first edge wins a tie. The indices are sorted,
    ///     so the caller's edge order is kept.
    /// </summary>
    /// <param name="edges">The horizontal edges of the element, in the order the contour is read.</param>
    /// <returns>The indices of the edges that form the plan contour of the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="edges" /> is <see langword="null" />.</exception>
    public static IReadOnlyList<int> SelectLowestPerPlanLine(IReadOnlyList<EdgeCandidate> edges)
    {
        if (edges is null) throw new ArgumentNullException(nameof(edges));

        var planLines = new string[edges.Count];
        var elevations = new double[edges.Count];
        for (var index = 0; index < edges.Count; index++)
        {
            var edge = edges[index];
            planLines[index] = PlanLineKey(edge.StartX, edge.StartY, edge.EndX, edge.EndY);
            elevations[index] = edge.MinZ;
        }

        return SelectLowestPerPlanLine(planLines, elevations);
    }

    /// <summary>
    ///     Returns the indices of the edges that stay in the plan contour, from the already computed plan
    ///     signatures: for every signature one edge remains, the one with the lowest elevation; the first
    ///     edge wins a tie. The indices are sorted, so the caller's edge order is kept.
    /// </summary>
    /// <param name="planLines">
    ///     The plan signature per edge — <see cref="PlanLineKey" /> for a line or an arc,
    ///     <see cref="CirclePlanLineKey" /> for a closed circle.
    /// </param>
    /// <param name="elevations">The elevation per edge, in metres; the lowest of the edge endpoints.</param>
    /// <returns>The indices of the edges that form the plan contour of the element.</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="planLines" /> or <paramref name="elevations" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">The two lists have different lengths.</exception>
    public static IReadOnlyList<int> SelectLowestPerPlanLine(
        IReadOnlyList<string> planLines,
        IReadOnlyList<double> elevations)
    {
        if (planLines is null) throw new ArgumentNullException(nameof(planLines));
        if (elevations is null) throw new ArgumentNullException(nameof(elevations));
        if (planLines.Count != elevations.Count)
            throw new ArgumentException("The plan lines and the elevations must have the same length.", nameof(elevations));

        var best = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < planLines.Count; index++)
        {
            var key = planLines[index];
            if (best.TryGetValue(key, out var current) && elevations[current] <= elevations[index]) continue;

            best[key] = index;
        }

        return best.Values.OrderBy(index => index).ToList();
    }

    /// <summary>Quantizes a projected point to the signature grid.</summary>
    private static string Quantize(double x, double y) =>
        Quantize(x) + "," + Quantize(y);

    /// <summary>Quantizes one projected coordinate to the signature grid.</summary>
    private static long Quantize(double value) =>
        (long)Math.Round(value / SignatureGridMeters, MidpointRounding.AwayFromZero);
}
