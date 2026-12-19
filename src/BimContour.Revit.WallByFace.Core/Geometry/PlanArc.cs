using System;

namespace BimContour.Revit.WallByFace.Core.Geometry;

/// <summary>
///     A directed circular arc in the building plan, feet. The arc spans less than a full circle; the
///     direction of the traversal is kept explicitly, because the left offset side of an arc depends on
///     it.
/// </summary>
public sealed class PlanArc : PlanCurve
{
    private const double PointTolerance = 1e-6;
    private const double MinimumRadius = 1e-9;
    private const double MinimumSweep = 1e-9;
    private const double FullTurn = 2.0 * Math.PI;

    private readonly double _startAngle;
    private readonly double _sweepAngle;

    /// <summary>Creates the arc.</summary>
    /// <param name="center">The circle center, feet.</param>
    /// <param name="radius">The circle radius, feet; must be positive.</param>
    /// <param name="start">The start point; it must lie on the circle within 1e-6 ft.</param>
    /// <param name="end">The end point; it must lie on the circle within 1e-6 ft.</param>
    /// <param name="isCounterClockwise">
    ///     <see langword="true" /> when the arc is traversed counter-clockwise from
    ///     <paramref name="start" /> to <paramref name="end" />.
    /// </param>
    /// <exception cref="ArgumentException">
    ///     The radius is not positive, an endpoint does not lie on the circle, or the arc is a full
    ///     circle (a zero sweep).
    /// </exception>
    public PlanArc(PlanPoint center, double radius, PlanPoint start, PlanPoint end, bool isCounterClockwise)
    {
        if (radius <= MinimumRadius)
            throw new ArgumentException("Радиус дуги должен быть больше нуля.", nameof(radius));
        if (double.IsNaN(radius) || double.IsInfinity(radius))
            throw new ArgumentException("Радиус дуги должен быть конечным числом.", nameof(radius));
        if (Math.Abs(start.DistanceTo(center) - radius) > PointTolerance)
            throw new ArgumentException("Начальная точка дуги не лежит на окружности.", nameof(start));
        if (Math.Abs(end.DistanceTo(center) - radius) > PointTolerance)
            throw new ArgumentException("Конечная точка дуги не лежит на окружности.", nameof(end));

        Center = center;
        Radius = radius;
        Start = start;
        End = end;
        IsCounterClockwise = isCounterClockwise;

        _startAngle = AngleOf(start);

        var sweep = AngleOf(end) - _startAngle;
        while (sweep < 0.0) sweep += FullTurn;
        while (sweep >= FullTurn) sweep -= FullTurn;
        if (sweep <= MinimumSweep || sweep >= FullTurn - MinimumSweep)
            throw new ArgumentException(
                "Дуга должна иметь ненулевой раствор и не быть полной окружностью.",
                nameof(end));

        _sweepAngle = isCounterClockwise ? sweep : sweep - FullTurn;
    }

    /// <inheritdoc />
    public override PlanCurveKind Kind => PlanCurveKind.Arc;

    /// <summary>The circle center, feet.</summary>
    public PlanPoint Center { get; }

    /// <summary>The circle radius, feet.</summary>
    public double Radius { get; }

    /// <summary>True when the arc is traversed counter-clockwise from <see cref="Start" /> to <see cref="End" />.</summary>
    public bool IsCounterClockwise { get; }

    /// <summary>The angle of the start point around the center, radians.</summary>
    public double StartAngle => _startAngle;

    /// <summary>The signed sweep angle, radians: positive for a counter-clockwise arc.</summary>
    public double SweepAngle => _sweepAngle;

    /// <inheritdoc />
    public override PlanPoint Start { get; }

    /// <inheritdoc />
    public override PlanPoint End { get; }

    /// <inheritdoc />
    public override double Length => Radius * Math.Abs(_sweepAngle);

    /// <inheritdoc />
    public override PlanPoint PointAt(double t)
    {
        var angle = _startAngle + _sweepAngle * t;
        return PointOnCircle(angle);
    }

    /// <inheritdoc />
    public override PlanPoint TangentAt(double t)
    {
        var angle = _startAngle + _sweepAngle * t;
        var direction = IsCounterClockwise
            ? new PlanPoint(-Math.Sin(angle), Math.Cos(angle))
            : new PlanPoint(Math.Sin(angle), -Math.Cos(angle));
        return direction.Normalized();
    }

    /// <inheritdoc />
    public override PlanCurve Reversed() => new PlanArc(Center, Radius, End, Start, !IsCounterClockwise);

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The new radius is not positive: the arc collapses.</exception>
    public override PlanCurve Offset(double signedDistance)
    {
        var newRadius = Radius - (IsCounterClockwise ? signedDistance : -signedDistance);
        if (newRadius <= MinimumRadius)
            throw new ArgumentException("Радиус дуги схлопывается при смещении.", nameof(signedDistance));

        var endAngle = _startAngle + _sweepAngle;
        var start = Center + new PlanPoint(Math.Cos(_startAngle), Math.Sin(_startAngle)) * newRadius;
        var end = Center + new PlanPoint(Math.Cos(endAngle), Math.Sin(endAngle)) * newRadius;
        return new PlanArc(Center, newRadius, start, end, IsCounterClockwise);
    }

    /// <inheritdoc />
    public override bool IsTangentTo(PlanCurve next, double tolerance)
    {
        if (next is null) throw new ArgumentNullException(nameof(next));

        return AreTangentsAligned(TangentAt(1.0), next.TangentAt(0.0), tolerance);
    }

    /// <summary>Returns a point of the circle at the given angle, feet.</summary>
    private PlanPoint PointOnCircle(double angle) =>
        Center + new PlanPoint(Math.Cos(angle), Math.Sin(angle)) * Radius;

    private double AngleOf(PlanPoint point) => Math.Atan2(point.Y - Center.Y, point.X - Center.X);
}
