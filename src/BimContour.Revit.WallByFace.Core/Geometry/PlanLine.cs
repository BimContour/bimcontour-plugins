using System;

namespace BimContour.Revit.WallByFace.Core.Geometry;

/// <summary>
///     A directed straight segment in the building plan, feet.
/// </summary>
public sealed class PlanLine : PlanCurve
{
    private const double MinimumLength = 1e-9;

    /// <summary>Creates the segment.</summary>
    /// <param name="start">The start point, feet.</param>
    /// <param name="end">The end point, feet; it must differ from <paramref name="start" />.</param>
    /// <exception cref="ArgumentException">The segment has zero length.</exception>
    public PlanLine(PlanPoint start, PlanPoint end)
    {
        if (start.DistanceTo(end) <= MinimumLength)
            throw new ArgumentException("Длина отрезка должна быть больше нуля.", nameof(end));

        Start = start;
        End = end;
    }

    /// <inheritdoc />
    public override PlanCurveKind Kind => PlanCurveKind.Line;

    /// <inheritdoc />
    public override PlanPoint Start { get; }

    /// <inheritdoc />
    public override PlanPoint End { get; }

    /// <inheritdoc />
    public override double Length => Start.DistanceTo(End);

    /// <inheritdoc />
    public override PlanPoint PointAt(double t) => Start + (End - Start) * t;

    /// <inheritdoc />
    public override PlanPoint TangentAt(double t) => (End - Start).Normalized();

    /// <inheritdoc />
    public override PlanCurve Reversed() => new PlanLine(End, Start);

    /// <inheritdoc />
    public override PlanCurve Offset(double signedDistance)
    {
        var normal = (End - Start).LeftNormal();
        var shift = normal * signedDistance;
        return new PlanLine(Start + shift, End + shift);
    }

    /// <inheritdoc />
    public override bool IsTangentTo(PlanCurve next, double tolerance)
    {
        if (next is null) throw new ArgumentNullException(nameof(next));

        return AreTangentsAligned(TangentAt(1.0), next.TangentAt(0.0), tolerance);
    }
}
