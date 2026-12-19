using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     One chain of selected edges: the edges whose endpoints coincide, so one hosted sweep created by
///     a single reference array runs along all of them. The indices point into the edge list the chain
///     was built from.
/// </summary>
public sealed class EdgeChain
{
    /// <summary>Creates the chain.</summary>
    /// <param name="edgeIndices">The indices of the chain edges in the input list.</param>
    public EdgeChain(IReadOnlyList<int> edgeIndices)
    {
        if (edgeIndices is null) throw new ArgumentNullException(nameof(edgeIndices));

        var indices = new List<int>(edgeIndices);
        indices.Sort();
        EdgeIndices = new ReadOnlyCollection<int>(indices);
    }

    /// <summary>
    ///     The indices of the chain edges in the input list, ascending. One chain gives one profile
    ///     element: the segments of the chain are created together and join at the shared corners.
    /// </summary>
    public IReadOnlyList<int> EdgeIndices { get; }
}
