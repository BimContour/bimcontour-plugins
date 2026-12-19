using System;
using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Contours;

/// <summary>
///     A closed contour walk: the ordered sides, its plan area and the merged lines. The builder sets
///     <see cref="IsHole" /> and <see cref="Groups" /> after stitching.
/// </summary>
public sealed class ContourWalk
{
    /// <summary>Creates a walk from the ordered sides.</summary>
    public ContourWalk(IReadOnlyList<ContourSide> sides)
    {
        if (sides is null) throw new ArgumentNullException(nameof(sides));

        Sides = sides;
        Vertices = BuildVertices(sides);
        SignedArea = PlanarGeometry.SignedArea(Vertices);
        Groups = Array.Empty<ContourGroup>();
    }

    /// <summary>The ordered sides of the walk.</summary>
    public IReadOnlyList<ContourSide> Sides { get; }

    /// <summary>The walk vertices (the start of each side).</summary>
    public IReadOnlyList<PlanPoint> Vertices { get; }

    /// <summary>The signed plan area; positive is counter-clockwise.</summary>
    public double SignedArea { get; }

    /// <summary>The absolute plan area, square feet.</summary>
    public double Area => Math.Abs(SignedArea);

    /// <summary>True when the walk runs clockwise on the plan, the convention of the pipeline.</summary>
    public bool IsClockwise => SignedArea < 0.0;

    /// <summary>True when the walk is an opening of another walk rather than an outer perimeter.</summary>
    public bool IsHole { get; internal set; }

    /// <summary>The merged straight lines of the walk.</summary>
    public IReadOnlyList<ContourGroup> Groups { get; internal set; }

    private static IReadOnlyList<PlanPoint> BuildVertices(IReadOnlyList<ContourSide> sides)
    {
        var vertices = new List<PlanPoint>(sides.Count);
        foreach (var side in sides) vertices.Add(side.Start);
        return vertices;
    }
}
