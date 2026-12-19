using System;
using System.Collections.Generic;

namespace BimContour.Revit.ElementLength.Core.Geometry;

/// <summary>
///     The principal axes of a point cloud: the orthonormal basis ordered by decreasing variance.
///     The first axis is the element's longitudinal direction (the eigenvector of the largest
///     dispersion), the second and third span the cross-section.
/// </summary>
public sealed class PrincipalAxes
{
    private const int MaxIterations = 300;
    private const double InvalidStartThreshold = 1e-12;
    private const double ConvergenceTolerance = 1e-9;

    private static readonly Point3[] Starts =
    [
        new(1.0, 0.0, 0.0),
        new(0.0, 1.0, 0.0),
        new(0.0, 0.0, 1.0)
    ];

    public PrincipalAxes(
        Point3 axis1,
        Point3 axis2,
        Point3 axis3,
        double eigenvalue1,
        double eigenvalue2,
        double eigenvalue3)
    {
        Axis1 = axis1;
        Axis2 = axis2;
        Axis3 = axis3;
        Eigenvalue1 = eigenvalue1;
        Eigenvalue2 = eigenvalue2;
        Eigenvalue3 = eigenvalue3;
    }

    /// <summary>The direction of the largest dispersion — the element axis.</summary>
    public Point3 Axis1 { get; }

    /// <summary>The direction of the second-largest dispersion — the wider side of the section.</summary>
    public Point3 Axis2 { get; }

    /// <summary>The direction of the smallest dispersion — the thinner side of the section.</summary>
    public Point3 Axis3 { get; }

    public double Eigenvalue1 { get; }

    public double Eigenvalue2 { get; }

    public double Eigenvalue3 { get; }

    /// <summary>
    ///     Computes the principal axes through PCA by the power method: three start vectors per axis,
    ///     the best (largest eigenvalue) wins; the second axis is computed on the deflated covariance
    ///     <c>C − λ₁·v₁·v₁ᵀ</c>; the third is the cross product. Returns <see langword="null" /> for a
    ///     degenerate cloud — fewer than two points or zero dispersion.
    /// </summary>
    public static PrincipalAxes? Compute(IReadOnlyList<Point3> points)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Count < 2) return null;

        var mean = Mean(points);
        var covariance = ComputeCovariance(points, mean);
        if (covariance.Trace < InvalidStartThreshold) return null;

        if (!TryDominantEigenvector(covariance, out var axis1, out var eigenvalue1)) return null;

        var deflated = covariance.MinusRankOne(axis1, eigenvalue1);
        if (!TryDominantEigenvector(deflated, out var axis2, out var eigenvalue2))
            axis2 = PerpendicularFallback(axis1);

        var axis3 = Point3.Cross(axis1, axis2).Normalized();
        var eigenvalue3 = Rayleigh(covariance, axis3);

        return new PrincipalAxes(axis1, axis2, axis3, eigenvalue1, eigenvalue2, eigenvalue3);
    }

    /// <summary>The span of the points' projections onto the axis: <c>max(dot) − min(dot)</c>.</summary>
    public static double ProjectionSpan(IReadOnlyList<Point3> points, Point3 axis)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Count == 0) return 0.0;

        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        foreach (var point in points)
        {
            var projection = point.Dot(axis);
            if (projection < minimum) minimum = projection;
            if (projection > maximum) maximum = projection;
        }

        return maximum - minimum;
    }

    private static Point3 Mean(IReadOnlyList<Point3> points)
    {
        double sumX = 0.0;
        double sumY = 0.0;
        double sumZ = 0.0;
        foreach (var point in points)
        {
            sumX += point.X;
            sumY += point.Y;
            sumZ += point.Z;
        }

        var count = points.Count;
        return new Point3(sumX / count, sumY / count, sumZ / count);
    }

    private static Covariance ComputeCovariance(IReadOnlyList<Point3> points, Point3 mean)
    {
        double c00 = 0.0;
        double c01 = 0.0;
        double c02 = 0.0;
        double c11 = 0.0;
        double c12 = 0.0;
        double c22 = 0.0;

        foreach (var point in points)
        {
            var x = point.X - mean.X;
            var y = point.Y - mean.Y;
            var z = point.Z - mean.Z;

            c00 += x * x;
            c01 += x * y;
            c02 += x * z;
            c11 += y * y;
            c12 += y * z;
            c22 += z * z;
        }

        return new Covariance(c00, c01, c02, c11, c12, c22);
    }

    private static bool TryDominantEigenvector(Covariance covariance, out Point3 eigenvector, out double eigenvalue)
    {
        eigenvector = default;
        eigenvalue = 0.0;

        var best = double.NegativeInfinity;
        foreach (var start in Starts)
        {
            if (!PowerIterate(covariance, start, out var candidate, out var candidateEigenvalue)) continue;
            if (candidateEigenvalue <= best) continue;

            best = candidateEigenvalue;
            eigenvector = candidate;
            eigenvalue = candidateEigenvalue;
        }

        return best > double.NegativeInfinity;
    }

    /// <summary>
    ///     Power iteration from one start vector. The start is invalid when the covariance maps it to
    ///     (near) zero — a direction the cloud has no dispersion in; the next start is tried then.
    ///     Convergence is judged on the eigenvalue change, as validated on the reference model.
    /// </summary>
    private static bool PowerIterate(Covariance covariance, Point3 start, out Point3 eigenvector, out double eigenvalue)
    {
        eigenvector = default;
        eigenvalue = 0.0;

        var product = covariance.Multiply(start);
        if (product.Length < InvalidStartThreshold) return false;

        var vector = product.Normalized();
        var previousEigenvalue = Rayleigh(covariance, vector);

        for (var iteration = 0; iteration < MaxIterations; iteration++)
        {
            product = covariance.Multiply(vector);
            if (product.Length < InvalidStartThreshold)
            {
                // The matrix degenerated mid-iteration; the current vector is the best available.
                eigenvector = vector;
                eigenvalue = previousEigenvalue;
                return true;
            }

            var next = product.Normalized();
            var nextEigenvalue = Rayleigh(covariance, next);
            if (Math.Abs(nextEigenvalue - previousEigenvalue)
                < ConvergenceTolerance * Math.Max(1.0, Math.Abs(nextEigenvalue)))
            {
                eigenvector = next;
                eigenvalue = nextEigenvalue;
                return true;
            }

            vector = next;
            previousEigenvalue = nextEigenvalue;
        }

        eigenvector = vector;
        eigenvalue = previousEigenvalue;
        return true;
    }

    private static double Rayleigh(Covariance covariance, Point3 vector) => vector.Dot(covariance.Multiply(vector));

    /// <summary>
    ///     An arbitrary unit vector perpendicular to <paramref name="axis" />, for a cloud with zero
    ///     dispersion outside the axis (the deflated matrix has no dominant direction). The reference
    ///     basis vector is the one least parallel to the axis, so the cross product never degenerates.
    /// </summary>
    private static Point3 PerpendicularFallback(Point3 axis)
    {
        var reference = Math.Abs(axis.X) <= Math.Abs(axis.Y) && Math.Abs(axis.X) <= Math.Abs(axis.Z)
            ? new Point3(1.0, 0.0, 0.0)
            : Math.Abs(axis.Y) <= Math.Abs(axis.Z)
                ? new Point3(0.0, 1.0, 0.0)
                : new Point3(0.0, 0.0, 1.0);

        var perpendicular = Point3.Cross(axis, reference);
        var norm = perpendicular.Length;
        return norm < InvalidStartThreshold
            ? Point3.Cross(axis, new Point3(0.0, 1.0, 0.0)).Normalized()
            : perpendicular / norm;
    }

    private readonly struct Covariance
    {
        public Covariance(double c00, double c01, double c02, double c11, double c12, double c22)
        {
            C00 = c00;
            C01 = c01;
            C02 = c02;
            C11 = c11;
            C12 = c12;
            C22 = c22;
        }

        public double C00 { get; }

        public double C01 { get; }

        public double C02 { get; }

        public double C11 { get; }

        public double C12 { get; }

        public double C22 { get; }

        public double Trace => C00 + C11 + C22;

        public Point3 Multiply(Point3 vector)
        {
            return new Point3(
                C00 * vector.X + C01 * vector.Y + C02 * vector.Z,
                C01 * vector.X + C11 * vector.Y + C12 * vector.Z,
                C02 * vector.X + C12 * vector.Y + C22 * vector.Z);
        }

        /// <summary>The covariance with the rank-one component of <paramref name="axis" /> removed.</summary>
        public Covariance MinusRankOne(Point3 axis, double eigenvalue)
        {
            return new Covariance(
                C00 - eigenvalue * axis.X * axis.X,
                C01 - eigenvalue * axis.X * axis.Y,
                C02 - eigenvalue * axis.X * axis.Z,
                C11 - eigenvalue * axis.Y * axis.Y,
                C12 - eigenvalue * axis.Y * axis.Z,
                C22 - eigenvalue * axis.Z * axis.Z);
        }
    }
}
