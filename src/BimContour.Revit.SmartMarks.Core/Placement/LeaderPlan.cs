using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;

namespace BimContour.Revit.SmartMarks.Core.Placement;

/// <summary>The orientation of a leader line: horizontal, vertical or a straight diagonal.</summary>
public enum LeaderOrientation
{
    /// <summary>No axis-aligned leader; the leader is a straight line from the head to the end.</summary>
    None,

    /// <summary>The head, elbow and end run horizontally at the end's Y.</summary>
    Horizontal,

    /// <summary>The head, elbow and end run vertically at the end's X.</summary>
    Vertical
}

/// <summary>
///     The computed leader of a tag: the end point inside the room, the elbow and the resulting visible
///     length. Coordinates are millimetres; the Revit layer converts them to feet when it writes
///     <c>LeaderEnd</c> and <c>LeaderElbow</c>.
/// </summary>
public sealed class LeaderPlan
{
    /// <summary>Creates a leader plan.</summary>
    public LeaderPlan(PlanPoint end, PlanPoint elbow, bool hasElbow, LeaderOrientation orientation, double lengthMm)
    {
        End = end;
        Elbow = elbow;
        HasElbow = hasElbow;
        Orientation = orientation;
        LengthMillimeters = lengthMm;
    }

    /// <summary>The leader end, inside the room and near the wall.</summary>
    public PlanPoint End { get; }

    /// <summary>The elbow; meaningful only when <see cref="HasElbow" /> is true.</summary>
    public PlanPoint Elbow { get; }

    /// <summary>True when the leader is drawn as two segments through <see cref="Elbow" />.</summary>
    public bool HasElbow { get; }

    /// <summary>The leader orientation.</summary>
    public LeaderOrientation Orientation { get; }

    /// <summary>The visible leader length, mm.</summary>
    public double LengthMillimeters { get; }
}
