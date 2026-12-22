using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.CurtainWallRounding.Core.Rounding;

namespace BimContour.Revit.CurtainWallRounding.Core.Planning;

/// <summary>The rounding plan of one document scan: one row per curtain wall in scope.</summary>
public sealed class RoundingPlan
{
    /// <summary>Creates a plan from the ordered rows.</summary>
    /// <param name="rows">The planned rows, one per curtain wall in scope.</param>
    /// <param name="direction">The rounding direction the rows were computed with.</param>
    public RoundingPlan(IReadOnlyList<RoundingPlanRow> rows, RoundingDirection direction)
    {
        Rows = rows;
        Direction = direction;
    }

    /// <summary>The planned rows, one per curtain wall in scope.</summary>
    public IReadOnlyList<RoundingPlanRow> Rows { get; }

    /// <summary>The rounding direction the rows were computed with.</summary>
    public RoundingDirection Direction { get; }

    /// <summary>How many curtain walls are in scope.</summary>
    public int Total => Rows.Count;

    /// <summary>How many curtain walls get a new length.</summary>
    public int ToRound => Rows.Count(row => row.Action == RoundingAction.Round);

    /// <summary>How many curtain walls are already multiples of five.</summary>
    public int Unchanged => Rows.Count(row => row.Action == RoundingAction.Unchanged);

    /// <summary>How many curtain walls are skipped as unsupported.</summary>
    public int Skipped => Rows.Count(row => row.Action == RoundingAction.Skip);
}
