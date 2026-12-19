using System;
using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Contours;

namespace BimContour.Revit.SmartContour.Core.Union;

/// <summary>
///     The result of the plan union: the closed walks (the largest first), the merged lines of the
///     outer perimeters, the openings and the covered inner edges, plus the diagnostics counters.
/// </summary>
public sealed class PlanUnionResult
{
    /// <summary>Creates a result.</summary>
    public PlanUnionResult(
        IReadOnlyList<ContourWalk> walks,
        IReadOnlyList<ContourGroup> perimeterGroups,
        IReadOnlyList<ContourGroup> holeGroups,
        IReadOnlyList<ContourGroup> innerGroups,
        int unclosedSideCount,
        int duplicatesDropped)
    {
        Walks = walks ?? throw new ArgumentNullException(nameof(walks));
        PerimeterGroups = perimeterGroups ?? throw new ArgumentNullException(nameof(perimeterGroups));
        HoleGroups = holeGroups ?? throw new ArgumentNullException(nameof(holeGroups));
        InnerGroups = innerGroups ?? throw new ArgumentNullException(nameof(innerGroups));
        UnclosedSideCount = unclosedSideCount;
        DuplicatesDropped = duplicatesDropped;
    }

    /// <summary>An empty result: no closed contour was built.</summary>
    public static PlanUnionResult Empty { get; } = new(
        Array.Empty<ContourWalk>(),
        Array.Empty<ContourGroup>(),
        Array.Empty<ContourGroup>(),
        Array.Empty<ContourGroup>(),
        0,
        0);

    /// <summary>The closed walks, largest real area first.</summary>
    public IReadOnlyList<ContourWalk> Walks { get; }

    /// <summary>The merged lines of the outer perimeters.</summary>
    public IReadOnlyList<ContourGroup> PerimeterGroups { get; }

    /// <summary>The merged lines of the openings.</summary>
    public IReadOnlyList<ContourGroup> HoleGroups { get; }

    /// <summary>The merged chains of the covered inner edges.</summary>
    public IReadOnlyList<ContourGroup> InnerGroups { get; }

    /// <summary>The number of sides left outside every closed walk.</summary>
    public int UnclosedSideCount { get; }

    /// <summary>The number of coincident sub-edges dropped by deduplication.</summary>
    public int DuplicatesDropped { get; }

    /// <summary>True when at least one closed perimeter walk was built.</summary>
    public bool HasContour => Walks.Count > 0 && PerimeterGroups.Count > 0;

    /// <summary>The net union area: outer walks minus the openings, square feet.</summary>
    public double AreaSquareFeet
    {
        get
        {
            var area = 0.0;
            foreach (var walk in Walks) area += walk.IsHole ? -walk.Area : walk.Area;
            return Math.Max(0.0, area);
        }
    }
}
