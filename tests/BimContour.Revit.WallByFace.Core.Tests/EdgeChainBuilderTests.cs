using BimContour.Revit.WallByFace.Core.Targets;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>
///     The chain building: which selected edges belong to one future profile element — the connected
///     components of edges whose endpoints coincide within the tolerance.
/// </summary>
public class EdgeChainBuilderTests
{
    private const double Tolerance = 0.002;

    [Test]
    public async Task Two_Edges_Sharing_A_Corner_Form_One_Chain()
    {
        var edges = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(1, 0, 0, 1, 1, 0)
        };

        var chains = EdgeChainBuilder.Build(edges, Tolerance);

        await Assert.That(chains.Count).IsEqualTo(1);
        await Assert.That(chains[0].EdgeIndices).IsEquivalentTo(new[] { 0, 1 });
    }

    [Test]
    public async Task Chains_Are_Ordered_By_Minimum_Edge_Index()
    {
        // The second edge is separate; the third continues the first one.
        var edges = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(10, 0, 0, 11, 0, 0),
            Edge(1, 0, 0, 1, 1, 0)
        };

        var chains = EdgeChainBuilder.Build(edges, Tolerance);

        await Assert.That(chains.Count).IsEqualTo(2);
        await Assert.That(chains[0].EdgeIndices).IsEquivalentTo(new[] { 0, 2 });
        await Assert.That(chains[1].EdgeIndices).IsEquivalentTo(new[] { 1 });
    }

    [Test]
    public async Task Chain_Indices_Are_Ascending()
    {
        // The geometry order is not the chain order: edge 2 closes the chain of edges 0 and 1.
        var edges = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(1, 0, 0, 1, 1, 0),
            Edge(1, 1, 0, 2, 1, 0)
        };

        var chains = EdgeChainBuilder.Build(edges, Tolerance);

        await Assert.That(chains.Count).IsEqualTo(1);
        await Assert.That(chains[0].EdgeIndices).IsEquivalentTo(new[] { 0, 1, 2 });
    }

    [Test]
    public async Task A_Long_Polyline_Is_One_Chain()
    {
        var edges = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(1, 0, 0, 2, 0, 0),
            Edge(2, 0, 0, 3, 0, 0),
            Edge(3, 0, 0, 4, 0, 0)
        };

        var chains = EdgeChainBuilder.Build(edges, Tolerance);

        await Assert.That(chains.Count).IsEqualTo(1);
        await Assert.That(chains[0].EdgeIndices).IsEquivalentTo(new[] { 0, 1, 2, 3 });
    }

    [Test]
    public async Task A_Gap_Breademo_The_Chain()
    {
        var edges = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(1.01, 0, 0, 2, 0, 0)
        };

        var chains = EdgeChainBuilder.Build(edges, Tolerance);

        await Assert.That(chains.Count).IsEqualTo(2);
    }

    [Test]
    public async Task The_Tolerance_Bridges_A_Small_Gap()
    {
        var edges = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(1.001, 0, 0, 2, 0, 0)
        };

        var chains = EdgeChainBuilder.Build(edges, Tolerance);

        await Assert.That(chains.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Reversed_Edge_Direction_Still_Connects()
    {
        // The two edges are read in opposite directions: the shared corner is the end of the first and
        // the start of the second one in one read, the end of both in another.
        var edges = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(1, 1, 0, 1, 0, 0)
        };

        var chains = EdgeChainBuilder.Build(edges, Tolerance);

        await Assert.That(chains.Count).IsEqualTo(1);
        await Assert.That(chains[0].EdgeIndices).IsEquivalentTo(new[] { 0, 1 });
    }

    [Test]
    public async Task A_Single_Edge_Forms_A_Chain()
    {
        var chains = EdgeChainBuilder.Build(new[] { Edge(0, 0, 0, 1, 0, 0) }, Tolerance);

        await Assert.That(chains.Count).IsEqualTo(1);
        await Assert.That(chains[0].EdgeIndices).IsEquivalentTo(new[] { 0 });
    }

    [Test]
    public async Task No_Edges_Give_No_Chains()
    {
        var chains = EdgeChainBuilder.Build(Array.Empty<EdgeCandidate>(), Tolerance);

        await Assert.That(chains).IsEmpty();
    }

    [Test]
    public async Task Diagonal_Corners_Do_Not_Connect()
    {
        // The endpoints are 1 m apart in both X and Y: the edges only meet at a corner if some endpoint
        // pair coincides, and these do not.
        var edges = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(1, 1, 0, 2, 1, 0)
        };

        var chains = EdgeChainBuilder.Build(edges, Tolerance);

        await Assert.That(chains.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Zero_Tolerance_Connects_Exact_Corners_Only()
    {
        var exact = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(1, 0, 0, 2, 0, 0)
        };
        var almost = new[]
        {
            Edge(0, 0, 0, 1, 0, 0),
            Edge(1.001, 0, 0, 2, 0, 0)
        };

        await Assert.That(EdgeChainBuilder.Build(exact, 0).Count).IsEqualTo(1);
        await Assert.That(EdgeChainBuilder.Build(almost, 0).Count).IsEqualTo(2);
    }

    [Test]
    public async Task Build_Rejects_A_Null_List()
    {
        await Assert.That(() => EdgeChainBuilder.Build(null!, Tolerance)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Build_Rejects_A_Non_Finite_Tolerance()
    {
        await Assert.That(() => EdgeChainBuilder.Build(Array.Empty<EdgeCandidate>(), double.NaN))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => EdgeChainBuilder.Build(Array.Empty<EdgeCandidate>(), double.PositiveInfinity))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Chain_Rejects_A_Null_Index_List()
    {
        await Assert.That(() => new EdgeChain(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Builds an edge candidate from its endpoints; the length follows from them.</summary>
    private static EdgeCandidate Edge(double startX, double startY, double startZ, double endX, double endY, double endZ)
    {
        var dx = endX - startX;
        var dy = endY - startY;
        var dz = endZ - startZ;
        var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);

        return new EdgeCandidate(length, startX, startY, startZ, endX, endY, endZ);
    }
}
