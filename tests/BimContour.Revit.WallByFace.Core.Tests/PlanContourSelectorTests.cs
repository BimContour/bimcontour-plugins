using BimContour.Revit.WallByFace.Core.Targets;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>
///     The plan-contour math: the horizontal contours of a roof repeat in plan (the top contour lies
///     above the bottom one, a layered solid repeats each line at every layer boundary), so the whole
///     contour of the element is one edge per plan line — the lowest one.
/// </summary>
public class PlanContourSelectorTests
{
    [Test]
    public async Task Top_And_Bottom_Contour_Of_One_Line_Leave_The_Lower_Edge()
    {
        var top = Edge(0, 0, 11.0, 4, 0, 11.0);
        var bottom = Edge(0, 0, 10.9, 4, 0, 10.9);

        var selected = PlanContourSelector.SelectLowestPerPlanLine(new[] { top, bottom });

        await Assert.That(selected.Count).IsEqualTo(1);
        await Assert.That(selected[0]).IsEqualTo(1);
    }

    [Test]
    public async Task Different_Plan_Lines_Are_All_Kept()
    {
        var first = Edge(0, 0, 10, 4, 0, 10);
        var second = Edge(4, 0, 10, 4, 4, 10);

        var selected = PlanContourSelector.SelectLowestPerPlanLine(new[] { first, second });

        await Assert.That(selected.Count).IsEqualTo(2);
        await Assert.That(selected[0]).IsEqualTo(0);
        await Assert.That(selected[1]).IsEqualTo(1);
    }

    [Test]
    public async Task The_Direction_Of_The_Edge_Does_Not_Matter()
    {
        var forward = Edge(0, 0, 11, 4, 0, 11);
        var backward = Edge(4, 0, 10, 0, 0, 10);

        var selected = PlanContourSelector.SelectLowestPerPlanLine(new[] { forward, backward });

        await Assert.That(selected.Count).IsEqualTo(1);
        await Assert.That(selected[0]).IsEqualTo(1);
    }

    [Test]
    public async Task A_Layer_Boundary_Ten_Millimetres_Below_The_Top_Still_Leaves_One_Edge()
    {
        // The roof of the live model: each plan line repeats at the layer boundaries 10 mm apart.
        var edges = new[]
        {
            Edge(0, 0, 10.01, 4, 0, 10.01),
            Edge(0, 0, 10.00, 4, 0, 10.00),
            Edge(0, 0, 10.02, 4, 0, 10.02)
        };

        var selected = PlanContourSelector.SelectLowestPerPlanLine(edges);

        await Assert.That(selected.Count).IsEqualTo(1);
        await Assert.That(selected[0]).IsEqualTo(1);
    }

    [Test]
    public async Task Plan_Lines_Within_A_Millimetre_Share_One_Edge()
    {
        // The plan signature is a millimetre grid: floating point noise of the solid geometry does not
        // turn one contour line into two profiles.
        var first = Edge(0, 0, 10, 4, 0, 10);
        var noisy = Edge(0.0004, 0, 11, 4.0004, 0, 11);

        var selected = PlanContourSelector.SelectLowestPerPlanLine(new[] { first, noisy });

        await Assert.That(selected.Count).IsEqualTo(1);
    }

    [Test]
    public async Task A_Tie_Keeps_The_First_Edge()
    {
        var first = Edge(0, 0, 10, 4, 0, 10);
        var duplicate = Edge(0, 0, 10, 4, 0, 10);

        var selected = PlanContourSelector.SelectLowestPerPlanLine(new[] { first, duplicate });

        await Assert.That(selected.Count).IsEqualTo(1);
        await Assert.That(selected[0]).IsEqualTo(0);
    }

    [Test]
    public async Task Empty_Input_Gives_No_Edges()
    {
        var selected = PlanContourSelector.SelectLowestPerPlanLine(Array.Empty<EdgeCandidate>());

        await Assert.That(selected.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Multi_Tier_Contour_Keeps_One_Edge_Per_Tier_Line()
    {
        var lowerTier = Edge(0, 0, 10, 4, 0, 10);
        var upperTier = Edge(1, 1, 13, 3, 1, 13);
        var upperTierTop = Edge(1, 1, 13.2, 3, 1, 13.2);

        var selected = PlanContourSelector.SelectLowestPerPlanLine(new[] { lowerTier, upperTier, upperTierTop });

        await Assert.That(selected.Count).IsEqualTo(2);
        await Assert.That(selected[0]).IsEqualTo(0);
        await Assert.That(selected[1]).IsEqualTo(1);
    }

    [Test]
    public async Task Closed_Circles_Of_One_Roof_Share_One_Plan_Line()
    {
        // The bottom and the top circle of a round roof: the read arcs may start at different points and
        // go in different directions, so the circle plan line is its centre and its radius.
        var top = PlanContourSelector.CirclePlanLineKey(10, 20, 5);
        var bottom = PlanContourSelector.CirclePlanLineKey(10, 20, 5);

        var selected = PlanContourSelector.SelectLowestPerPlanLine(
            new[] { top, bottom },
            new[] { 11.0, 10.0 });

        await Assert.That(selected.Count).IsEqualTo(1);
        await Assert.That(selected[0]).IsEqualTo(1);
    }

    [Test]
    public async Task Circles_Are_Compared_By_Centre_And_Radius()
    {
        var inner = PlanContourSelector.CirclePlanLineKey(10, 20, 5);
        var outer = PlanContourSelector.CirclePlanLineKey(10, 20, 8);
        var otherCentre = PlanContourSelector.CirclePlanLineKey(12, 20, 5);

        var selected = PlanContourSelector.SelectLowestPerPlanLine(
            new[] { inner, outer, otherCentre },
            new[] { 10.0, 10.0, 10.0 });

        await Assert.That(selected.Count).IsEqualTo(3);
    }

    [Test]
    public async Task A_Circle_Never_Matches_A_Line_Key()
    {
        var line = PlanContourSelector.PlanLineKey(0, 0, 4, 0);
        var circle = PlanContourSelector.CirclePlanLineKey(0, 0, 2);

        var selected = PlanContourSelector.SelectLowestPerPlanLine(new[] { line, circle }, new[] { 10.0, 11.0 });

        await Assert.That(selected.Count).IsEqualTo(2);
    }

    [Test]
    public async Task The_Key_Overload_Keeps_The_Lowest_Edge_Of_A_Key()
    {
        var selected = PlanContourSelector.SelectLowestPerPlanLine(
            new[] { "a", "b", "a", "a" },
            new[] { 10.0, 12.0, 9.0, 11.0 });

        await Assert.That(selected.Count).IsEqualTo(2);
        await Assert.That(selected[0]).IsEqualTo(1);
        await Assert.That(selected[1]).IsEqualTo(2);
    }

    [Test]
    public async Task Different_List_Lengths_Throw()
    {
        await Assert.That(() => PlanContourSelector.SelectLowestPerPlanLine(new[] { "a", "b" }, new[] { 1.0 }))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Null_Arguments_Throw()
    {
        await Assert.That(() => PlanContourSelector.SelectLowestPerPlanLine(null!, null!))
            .Throws<ArgumentNullException>();
        await Assert.That(() => PlanContourSelector.SelectLowestPerPlanLine(new[] { "a" }, null!))
            .Throws<ArgumentNullException>();
    }

    private static EdgeCandidate Edge(double startX, double startY, double startZ, double endX, double endY, double endZ) =>
        new(Length(startX, startY, endX, endY), startX, startY, startZ, endX, endY, endZ);

    private static double Length(double startX, double startY, double endX, double endY) =>
        Math.Sqrt(Math.Pow(endX - startX, 2) + Math.Pow(endY - startY, 2));
}
