using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Geometry;
using BimContour.Revit.DuplicateFinder.Core.Units;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

/// <summary>
///     The axis rule: two linear elements of one category whose location axes lie on one line are
///     duplicates even when their boxes do not coincide within the tolerance. The live case is a beam
///     copied with another slope — its box grows far beyond the tolerance, its axis stays.
/// </summary>
public sealed class AxisDuplicateTests
{
    /// <summary><c>OST_StructuralFraming</c>: the category of the beams of the live case.</summary>
    private const long BeamsCategoryId = -2001320;

    private const string BeamsCategoryName = "Каркас несущий";

    /// <summary><c>OST_Doors</c>: another category the axis rule must keep apart.</summary>
    private const long DoorsCategoryId = -2000023;

    private const string DoorsCategoryName = "Двери";

    private const string FamilyName = "КаркасНесущий_Двутавр";

    private readonly DuplicateDetector _detector = new();

    private static Point3 PointMm(double xMm, double yMm, double zMm) => new(
        UnitConverter.MillimetersToFeet(xMm),
        UnitConverter.MillimetersToFeet(yMm),
        UnitConverter.MillimetersToFeet(zMm));

    private static Bounds3 BoxMm(double minXmm, double minYmm, double minZmm, double maxXmm, double maxYmm, double maxZmm) =>
        new(PointMm(minXmm, minYmm, minZmm), PointMm(maxXmm, maxYmm, maxZmm));

    private static ElementSnapshot Beam(
        long elementId,
        Axis3 axis,
        Bounds3 bounds,
        long hostId = 0,
        long categoryId = BeamsCategoryId,
        string categoryName = BeamsCategoryName) =>
        new(
            elementId,
            $"uid-{elementId}",
            categoryId,
            categoryName,
            "Уровень 1",
            FamilyName,
            "Балка 50Ш1",
            string.Empty,
            hostId,
            hostId > 0 ? "Основа 1" : string.Empty,
            bounds,
            0,
            string.Empty,
            axis);

    private static ElementSnapshot HorizontalBeam(long elementId) => Beam(
        elementId,
        new Axis3(PointMm(0, 0, -2850), PointMm(50000, 0, -2850)),
        BoxMm(0, -241, -3000, 50000, 241, -2700));

    private static ElementSnapshot SlopedBeam(long elementId) => Beam(
        elementId,
        new Axis3(PointMm(500, 0, -2850), PointMm(50000, 0, -3150)),
        BoxMm(500, -241, -3300, 50000, 241, -2700));

    [Test]
    public async Task SlopedCopyOfABeam_IsFoundByItsAxis()
    {
        var elements = new[] { HorizontalBeam(10), SlopedBeam(20) };

        var report = _detector.Detect(elements, TestData.Options(toleranceMm: 50));

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.DuplicateCount).IsEqualTo(1);

        var cluster = report.Clusters[0];
        await Assert.That(cluster.Kind).IsEqualTo(DuplicateKind.Axis);
        await Assert.That(cluster.IsAxis).IsTrue();
        await Assert.That(cluster.Primary.ElementId).IsEqualTo(10L);
        await Assert.That(string.Join(",", TestData.MemberIds(cluster))).IsEqualTo("10,20");

        // The boxes really do not match: the pair came from the axis rule only.
        await Assert.That(BoxComparer.Compare(elements[0].Bounds, elements[1].Bounds, TestData.Tolerance20Mm).IsMatch).IsFalse();
    }

    [Test]
    public async Task SameAxisOfDifferentCategories_IsNotADuplicate()
    {
        var door = Beam(
            20,
            new Axis3(PointMm(0, 0, -2850), PointMm(50000, 0, -2850)),
            BoxMm(0, -241, -3000, 50000, 241, -2700),
            categoryId: DoorsCategoryId,
            categoryName: DoorsCategoryName);

        var report = _detector.Detect(new[] { HorizontalBeam(10), door }, TestData.Options(toleranceMm: 50));

        await Assert.That(report.ClusterCount).IsEqualTo(0);
    }

    [Test]
    public async Task CollinearBeamsMeetingEndToEnd_AreNotDuplicates()
    {
        var next = Beam(
            20,
            new Axis3(PointMm(50000, 0, -2850), PointMm(100000, 0, -2850)),
            BoxMm(50000, -241, -3000, 100000, 241, -2700));

        var report = _detector.Detect(new[] { HorizontalBeam(10), next }, TestData.Options(toleranceMm: 50));

        await Assert.That(report.ClusterCount).IsEqualTo(0);
    }

    [Test]
    public async Task AxisPairIsBlockedByDifferentKnownHosts_WhenTheHostRuleIsOn()
    {
        var first = Beam(
            10,
            new Axis3(PointMm(0, 0, 0), PointMm(5000, 0, 0)),
            BoxMm(0, -241, -150, 5000, 241, 150),
            hostId: 100);
        var second = Beam(
            20,
            new Axis3(PointMm(0, 0, 0), PointMm(5000, 0, 0)),
            BoxMm(0, -200, -100, 4900, 250, 180),
            hostId: 200);

        await Assert.That(_detector.Detect(new[] { first, second }, TestData.Options(toleranceMm: 20, sameHostWallOnly: true)).ClusterCount).IsEqualTo(0);
        await Assert.That(_detector.Detect(new[] { first, second }, TestData.Options(toleranceMm: 20, sameHostWallOnly: false)).ClusterCount).IsEqualTo(1);
    }

    [Test]
    public async Task AxesFurtherApartThanTheTolerance_AreNotDuplicates()
    {
        var first = Beam(10, new Axis3(PointMm(0, 0, 0), PointMm(5000, 0, 0)), BoxMm(0, -241, -150, 5000, 241, 150));
        var second = Beam(20, new Axis3(PointMm(0, 30, 0), PointMm(5000, 30, 0)), BoxMm(0, -211, -150, 5000, 271, 150));

        await Assert.That(_detector.Detect(new[] { first, second }, TestData.Options(toleranceMm: 20)).ClusterCount).IsEqualTo(0);
        await Assert.That(_detector.Detect(new[] { first, second }, TestData.Options(toleranceMm: 50)).ClusterCount).IsEqualTo(1);
    }

    [Test]
    public async Task GeometryAndAxisLinksOfOneChain_ProduceOneAxisGroup()
    {
        // A and B coincide by their boxes, B and C by their axes: one group of three, reported as axis
        // matched because the group could not have been found by the boxes alone.
        var bounds = BoxMm(0, -241, -3000, 50000, 241, -2700);
        var first = Beam(10, new Axis3(PointMm(0, 0, -2850), PointMm(50000, 0, -2850)), bounds);
        var second = Beam(20, new Axis3(PointMm(0, 0, -2850), PointMm(50000, 0, -2850)), bounds);
        var third = SlopedBeam(30);

        var report = _detector.Detect(new[] { first, second, third }, TestData.Options(toleranceMm: 50));

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(3);
        await Assert.That(report.Clusters[0].Kind).IsEqualTo(DuplicateKind.Axis);
    }

    [Test]
    public async Task NestedGroup_StaysNestedWhenAnAxisPairJoinsIt()
    {
        var parent = new ElementSnapshot(
            10,
            "uid-10",
            BeamsCategoryId,
            BeamsCategoryName,
            "Уровень 1",
            FamilyName,
            "Тип 1",
            string.Empty,
            0,
            string.Empty,
            BoxMm(0, -241, -3000, 50000, 241, -2700),
            0,
            "05.03.01",
            new Axis3(PointMm(0, 0, -2850), PointMm(50000, 0, -2850)));
        var axisCopy = Beam(20, new Axis3(PointMm(500, 0, -2850), PointMm(50000, 0, -3150)), BoxMm(500, -241, -3300, 50000, 241, -2700));
        var nestedChild = new ElementSnapshot(
            30,
            "uid-30",
            DoorsCategoryId,
            DoorsCategoryName,
            "Уровень 1",
            "Семейство полотна",
            "Тип полотна",
            string.Empty,
            0,
            string.Empty,
            BoxMm(0, -100, -2900, 50000, 100, -2800),
            10,
            "05.03.01");

        var report = _detector.Detect(new[] { parent, axisCopy, nestedChild }, TestData.Options(toleranceMm: 50));

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(3);
        await Assert.That(report.Clusters[0].Kind).IsEqualTo(DuplicateKind.Nested);
        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(10L);
    }
}
