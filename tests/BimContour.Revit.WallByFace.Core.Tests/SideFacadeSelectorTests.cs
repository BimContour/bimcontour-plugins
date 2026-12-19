using BimContour.Revit.WallByFace.Core.Faces;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>
///     The choice of the single wall of a side-mode element: which of the big faces that look at the
///     building side is the main facade and becomes the wall, and which ones are only fallbacks.
/// </summary>
public class SideFacadeSelectorTests
{
    [Test]
    public async Task Empty_Facade_List_Randemo_Nothing()
    {
        var order = SideFacadeSelector.Rank(Array.Empty<SideFacadeCandidate>());

        await Assert.That(order.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Single_Facade_Is_Chosen()
    {
        var order = SideFacadeSelector.Rank(new[] { new SideFacadeCandidate(12.0, -0.98) });

        await Assert.That(order.Count).IsEqualTo(1);
        await Assert.That(order[0]).IsEqualTo(0);
    }

    [Test]
    public async Task Main_Face_Of_A_Cassette_Beats_Its_Narrow_Return()
    {
        // A metal cassette: one big face looking at the building and one return of the same element
        // that also looks at it, but at a slant. The return must not become the element's wall.
        var main = new SideFacadeCandidate(1.42, -0.95);
        var returnFace = new SideFacadeCandidate(1.35, -0.26);

        var order = SideFacadeSelector.Rank(new[] { returnFace, main });

        await Assert.That(order[0]).IsEqualTo(1);
        await Assert.That(order[1]).IsEqualTo(0);
    }

    [Test]
    public async Task Wider_Return_Still_Loses_To_A_Straight_Face()
    {
        // The return is even a bit wider than the main face: the direct look at the building breaks the
        // close tie.
        var main = new SideFacadeCandidate(1.35, -0.95);
        var returnFace = new SideFacadeCandidate(1.42, -0.26);

        var order = SideFacadeSelector.Rank(new[] { returnFace, main });

        await Assert.That(order[0]).IsEqualTo(1);
    }

    [Test]
    public async Task Larger_Sash_Leaf_Beats_Its_Frame_Return()
    {
        // An opening sash: the leaf and the frame return look at the building almost equally directly,
        // so the larger leaf is the main facade.
        var leaf = new SideFacadeCandidate(0.64, -0.71);
        var frame = new SideFacadeCandidate(0.21, -0.72);

        var order = SideFacadeSelector.Rank(new[] { frame, leaf });

        await Assert.That(order[0]).IsEqualTo(1);
    }

    [Test]
    public async Task Corner_Legs_Are_Ranked_By_How_Directly_They_Look_At_The_Building()
    {
        // A corner piece has two equal legs: the leg facing the building centre is the wall, the leg
        // running along the other facade is only a fallback.
        var facing = new SideFacadeCandidate(1.40, -0.95);
        var sideways = new SideFacadeCandidate(1.40, -0.22);

        var order = SideFacadeSelector.Rank(new[] { sideways, facing });

        await Assert.That(order[0]).IsEqualTo(1);
        await Assert.That(order[1]).IsEqualTo(0);
    }

    [Test]
    public async Task Equal_Scores_Keep_The_Geometry_Order()
    {
        var first = new SideFacadeCandidate(2.0, -0.50);
        var second = new SideFacadeCandidate(1.0, -1.00);

        var order = SideFacadeSelector.Rank(new[] { first, second });

        await Assert.That(order[0]).IsEqualTo(0);
        await Assert.That(order[1]).IsEqualTo(1);
    }

    [Test]
    public async Task Wide_Main_Face_Beats_A_Close_Aligned_Return()
    {
        // A row of facade panels along a long building: the main face of a far panel looks at the
        // building centre only at a slant, while its narrow end face looks almost straight along the
        // radius. The main face still becomes the wall: the area leads, the alignment is only a bonus —
        // before, the distance from the centre weighted the end face above the main one.
        var main = new SideFacadeCandidate(5.8, 0.47);
        var endFace = new SideFacadeCandidate(2.2, 0.99);

        var order = SideFacadeSelector.Rank(new[] { endFace, main });

        await Assert.That(order[0]).IsEqualTo(1);
    }

    [Test]
    public async Task Exterior_Side_Is_Ranked_By_The_Absolute_Alignment()
    {
        // The exterior side is the mirror image: the face looking away from the building has the
        // positive direction cosine, and the direct look at the side still breaks a close tie.
        var main = new SideFacadeCandidate(1.40, 0.95);
        var returnFace = new SideFacadeCandidate(1.42, 0.22);

        var order = SideFacadeSelector.Rank(new[] { returnFace, main });

        await Assert.That(order[0]).IsEqualTo(1);
    }
}
