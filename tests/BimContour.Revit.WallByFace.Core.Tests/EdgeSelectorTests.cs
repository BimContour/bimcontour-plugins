using BimContour.Revit.WallByFace.Core.Targets;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>
///     The edge-selection math: which edges of a roof or a floor become hosted profiles — the bottom
///     (eave) edges or the whole non-vertical contour — and which edges the length and the tolerance
///     reject.
/// </summary>
public class EdgeSelectorTests
{
    private const double ElementMinimumZ = 10.0;

    private static readonly EdgeRule Bottom = new(EdgeMode.Bottom);
    private static readonly EdgeRule Contour = new(EdgeMode.Contour);

    [Test]
    public async Task Bottom_Selects_An_Eave_Edge_At_The_Minimum_Elevation()
    {
        var edge = Edge(0, 0, ElementMinimumZ, 4, 0, ElementMinimumZ);

        await Assert.That(EdgeSelector.IsSelected(edge, Bottom, ElementMinimumZ)).IsTrue();
    }

    [Test]
    public async Task Bottom_Selects_An_Edge_Within_The_Tolerance()
    {
        // The bounding box min Z is not exactly the corner elevation: 1 mm of floating point noise is
        // accepted, 3 mm is not.
        var near = Edge(0, 0, ElementMinimumZ + 0.001, 4, 0, ElementMinimumZ - 0.001);
        var far = Edge(0, 0, ElementMinimumZ + 0.003, 4, 0, ElementMinimumZ);

        await Assert.That(EdgeSelector.IsSelected(near, Bottom, ElementMinimumZ)).IsTrue();
        await Assert.That(EdgeSelector.IsSelected(far, Bottom, ElementMinimumZ)).IsFalse();
    }

    [Test]
    public async Task Bottom_Rejects_A_Rake_Edge()
    {
        // A rake edge climbs from the eave to the ridge: only its lower end sits at the minimum.
        var rake = Edge(0, 0, ElementMinimumZ, 4, 0, ElementMinimumZ + 2);

        await Assert.That(EdgeSelector.IsSelected(rake, Bottom, ElementMinimumZ)).IsFalse();
    }

    [Test]
    public async Task Bottom_Without_The_Element_Minimum_Selects_Nothing()
    {
        var edge = Edge(0, 0, ElementMinimumZ, 4, 0, ElementMinimumZ);

        await Assert.That(EdgeSelector.IsSelected(edge, Bottom, null)).IsFalse();
    }

    [Test]
    public async Task Contour_Selects_Horizontal_And_Sloped_Edges()
    {
        var eave = Edge(0, 0, ElementMinimumZ, 4, 0, ElementMinimumZ);
        var rake = Edge(0, 0, ElementMinimumZ, 4, 0, ElementMinimumZ + 2);

        await Assert.That(EdgeSelector.IsSelected(eave, Contour, ElementMinimumZ)).IsTrue();
        await Assert.That(EdgeSelector.IsSelected(rake, Contour, ElementMinimumZ)).IsTrue();
    }

    [Test]
    public async Task Contour_Rejects_A_Vertical_Edge()
    {
        // A vertical side of a solid has no horizontal projection: Revit rejects it for a hosted sweep.
        var vertical = Edge(1, 0, ElementMinimumZ, 1, 0, ElementMinimumZ + 3);

        await Assert.That(EdgeSelector.IsSelected(vertical, Contour, ElementMinimumZ)).IsFalse();
    }

    [Test]
    public async Task Contour_Rejects_An_Edge_Without_A_Horizontal_Projection()
    {
        // A projected length equal to the tolerance is not enough: the edge has to be longer.
        var tiny = Edge(0, 0, ElementMinimumZ, 0.002, 0, ElementMinimumZ);

        await Assert.That(EdgeSelector.IsSelected(tiny, Contour, ElementMinimumZ)).IsFalse();
    }

    [Test]
    public async Task Both_Modes_Skip_An_Edge_Shorter_Than_The_Minimum()
    {
        var tiny = Edge(0, 0, ElementMinimumZ, 0.0005, 0, ElementMinimumZ);

        await Assert.That(EdgeSelector.IsSelected(tiny, Bottom, ElementMinimumZ)).IsFalse();
        await Assert.That(EdgeSelector.IsSelected(tiny, Contour, ElementMinimumZ)).IsFalse();
    }

    [Test]
    public async Task Zero_Length_Is_Rejected()
    {
        var degenerate = new EdgeCandidate(0, 1, 2, 3, 1, 2, 3);

        await Assert.That(EdgeSelector.IsSelected(degenerate, new EdgeRule(EdgeMode.Contour, 0), ElementMinimumZ)).IsFalse();
    }

    [Test]
    public async Task IsSelected_Rejects_A_Null_Rule()
    {
        var edge = Edge(0, 0, ElementMinimumZ, 4, 0, ElementMinimumZ);

        await Assert.That(() => EdgeSelector.IsSelected(edge, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Rule_Defaults_Are_Two_Millimetres_And_One_Millimetre()
    {
        var rule = new EdgeRule(EdgeMode.Bottom);

        await Assert.That(rule.ToleranceMeters).IsEqualTo(0.002);
        await Assert.That(rule.MinimumLengthMeters).IsEqualTo(0.001);
        await Assert.That(rule.Mode).IsEqualTo(EdgeMode.Bottom);
    }

    [Test]
    public async Task Rule_Clamps_Negative_Values_To_Zero()
    {
        var rule = new EdgeRule(EdgeMode.Contour, -1, -1);

        await Assert.That(rule.MinimumLengthMeters).IsEqualTo(0.0);
        await Assert.That(rule.ToleranceMeters).IsEqualTo(0.0);
    }

    [Test]
    public async Task Rule_Rejects_Non_Finite_Values()
    {
        await Assert.That(() => new EdgeRule(EdgeMode.Bottom, double.NaN)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new EdgeRule(EdgeMode.Bottom, 0, double.PositiveInfinity)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Edge_Mode_Values_Stay_Stable_For_The_Settings_File()
    {
        var bottom = (int)EdgeMode.Bottom;
        var contour = (int)EdgeMode.Contour;

        await Assert.That(bottom).IsEqualTo(0);
        await Assert.That(contour).IsEqualTo(1);
    }

    [Test]
    public async Task Candidate_Reports_Min_Max_And_Horizontal_Length()
    {
        var edge = Edge(1, 2, 10, 4, 6, 12);

        await Assert.That(edge.MinZ).IsEqualTo(10.0);
        await Assert.That(edge.MaxZ).IsEqualTo(12.0);
        await Assert.That(edge.HorizontalLength).IsEqualTo(5.0);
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
