using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Geometry;
using BimContour.Revit.DuplicateFinder.Core.Units;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

public sealed class DuplicateDetectorTests
{
    /// <summary><c>OST_StructuralFraming</c>: another category the geometric rule must keep apart.</summary>
    private const long BeamsCategoryId = -2001320;

    private const string BeamsCategoryName = "Несущие каркасы";

    private readonly DuplicateDetector _detector = new();

    private static async Task AssertClose(double actual, double expected, double epsilon = 1e-6)
    {
        await Assert.That(Math.Abs(actual - expected)).IsLessThan(epsilon);
    }

    private static DuplicateReport DetectPair(
        long firstHostId,
        long secondHostId,
        bool sameHostWallOnly = true,
        double toleranceMm = 20) =>
        new DuplicateDetector().Detect(
            new[]
            {
                TestData.Element(1, TestData.ElementBox(0), firstHostId),
                TestData.Element(2, TestData.ElementBox(0), secondHostId)
            },
            TestData.Options(toleranceMm, sameHostWallOnly));

    [Test]
    public async Task TwoIdenticalElements_ProduceOneClusterWhosePrimaryIsTheSmallerId()
    {
        var elements = new[]
        {
            TestData.Element(20, TestData.ElementBox(0)),
            TestData.Element(10, TestData.ElementBox(0))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ElementCount).IsEqualTo(2);
        await Assert.That(report.ElementsWithoutGeometry).IsEqualTo(0);
        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.DuplicateCount).IsEqualTo(1);

        var cluster = report.Clusters[0];
        await Assert.That(cluster.Number).IsEqualTo(1);
        await Assert.That(cluster.Members.Count).IsEqualTo(2);
        await Assert.That(cluster.Primary.ElementId).IsEqualTo(10L);
        await Assert.That(cluster.Members[0].Element.ElementId).IsEqualTo(10L);
        await Assert.That(cluster.Members[1].Element.ElementId).IsEqualTo(20L);
        await Assert.That(cluster.Members[0].IsPrimary).IsTrue();
        await Assert.That(cluster.Members[1].IsPrimary).IsFalse();

        // The primary element is the group's reference point: its own deviations are zero, its overlap 100 %.
        await AssertClose(cluster.Members[0].CenterDeviationMm, 0);
        await AssertClose(cluster.Members[0].SizeDeviationMm, 0);
        await AssertClose(cluster.Members[0].OverlapPercent, 100);
    }

    [Test]
    public async Task ThreeIdenticalElements_ProduceOneClusterWithOnePrimaryAndTwoDuplicates()
    {
        var elements = new[]
        {
            TestData.Element(3, TestData.ElementBox(0)),
            TestData.Element(1, TestData.ElementBox(0)),
            TestData.Element(2, TestData.ElementBox(0))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.DuplicateCount).IsEqualTo(2);

        var cluster = report.Clusters[0];
        await Assert.That(cluster.Members.Count).IsEqualTo(3);
        await Assert.That(cluster.Primary.ElementId).IsEqualTo(1L);
        await Assert.That(cluster.Members[0].Element.ElementId).IsEqualTo(1L);
        await Assert.That(cluster.Members[1].Element.ElementId).IsEqualTo(2L);
        await Assert.That(cluster.Members[2].Element.ElementId).IsEqualTo(3L);
        await Assert.That(cluster.Members.Count(member => member.IsPrimary)).IsEqualTo(1);
    }

    [Test]
    public async Task ChainOfTolerantMatches_FormsOneClusterEvenWhenTheEndsAreApart()
    {
        // A≈B and B≈C within 20 mm, A and C are 24 mm apart: the spec groups the chain A–B–C anyway.
        var step = UnitConverter.MillimetersToFeet(12);
        var elements = new[]
        {
            TestData.Element(1, TestData.ElementBox(0)),
            TestData.Element(2, TestData.ElementBox(step)),
            TestData.Element(3, TestData.ElementBox(2 * step))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(3);
        await Assert.That(report.DuplicateCount).IsEqualTo(2);

        // The ends really are not duplicates of each other, so the group came from the chain only.
        await Assert.That(BoxComparer.Compare(elements[0].Bounds, elements[2].Bounds, TestData.Tolerance20Mm).IsMatch).IsFalse();

        // Row deviations are measured against the primary element, not against the neighbour that matched.
        var members = report.Clusters[0].Members;
        await AssertClose(members[1].CenterDeviationMm, 12);
        await AssertClose(members[2].CenterDeviationMm, 24);
        await AssertClose(members[2].SizeDeviationMm, 0);
    }

    [Test]
    public async Task ElementsShiftedByFiveMillimetres_AreDuplicates()
    {
        // The spec's acceptance case: a 5 mm shift with the default 20 mm tolerance is still a duplicate.
        var shift = UnitConverter.MillimetersToFeet(5);
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(1, TestData.ElementBox(0)),
                TestData.Element(2, TestData.ElementBox(shift))
            },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ElementsShiftedByHalfAMetre_AreNotDuplicates()
    {
        // The other acceptance case: 500 mm is far beyond the 20 mm tolerance.
        var shift = UnitConverter.MillimetersToFeet(500);
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(1, TestData.ElementBox(0)),
                TestData.Element(2, TestData.ElementBox(shift))
            },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(0);
        await Assert.That(report.DuplicateCount).IsEqualTo(0);
    }

    [Test]
    public async Task ElementsWithSlightlyDifferentSizes_AreDuplicates()
    {
        // The tolerance also covers the size difference, not just the centre offset.
        var extra = UnitConverter.MillimetersToFeet(10);
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(1, TestData.ElementBox(0)),
                TestData.Element(
                    2,
                    TestData.Box(
                        0, 0, 0, TestData.ElementWidth + extra, TestData.ElementThickness, TestData.ElementHeight))
            },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await AssertClose(report.Clusters[0].Members[1].SizeDeviationMm, 10);
    }

    [Test]
    public async Task QuarterTurnedElement_IsFoundAsADuplicate()
    {
        // The size-permutation rule of BoxComparer must reach the detector: two elements in one opening,
        // one of them turned by 90° around the vertical axis, are one duplicate group.
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(1, TestData.ElementBox(0)),
                TestData.Element(
                    2,
                    TestData.Box(
                        0, 0, 0, TestData.ElementThickness, TestData.ElementWidth, TestData.ElementHeight))
            },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(2);
        await AssertClose(report.Clusters[0].Members[1].SizeDeviationMm, 0);
    }

    [Test]
    public async Task SameBoxOfDifferentCategories_IsNotADuplicate()
    {
        // v2: the geometric rule compares elements of one category only. A box that coincides with a box
        // of another category (a door-sized opening and a beam) is not a second record of one schedule.
        var elements = new[]
        {
            TestData.Element(1, TestData.ElementBox(0)),
            TestData.Element(
                2, TestData.ElementBox(0), categoryId: BeamsCategoryId, categoryName: BeamsCategoryName)
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ElementCount).IsEqualTo(2);
        await Assert.That(report.ClusterCount).IsEqualTo(0);
        await Assert.That(report.DuplicateCount).IsEqualTo(0);
    }

    [Test]
    public async Task SameBoxOfOneCategory_IsADuplicate()
    {
        // The same pair with one category on both sides is a duplicate, whatever the category is.
        var elements = new[]
        {
            TestData.Element(1, TestData.ElementBox(0), categoryId: BeamsCategoryId, categoryName: BeamsCategoryName),
            TestData.Element(2, TestData.ElementBox(0), categoryId: BeamsCategoryId, categoryName: BeamsCategoryName)
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(2);
        await Assert.That(report.DuplicateCount).IsEqualTo(1);
    }

    [Test]
    public async Task DifferentCategories_AreKeptApartInsideAChainOfCoincidences()
    {
        // A and B coincide, B and C coincide, but C belongs to another category: only A and B are grouped.
        var elements = new[]
        {
            TestData.Element(1, TestData.ElementBox(0)),
            TestData.Element(2, TestData.ElementBox(0)),
            TestData.Element(
                3, TestData.ElementBox(0), categoryId: BeamsCategoryId, categoryName: BeamsCategoryName)
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(2);
        await Assert.That(string.Join(",", TestData.MemberIds(report.Clusters[0]))).IsEqualTo("1,2");
    }

    [Test]
    public async Task ElementsFarApart_ProduceNoClusters()
    {
        var elements = new[]
        {
            TestData.Element(1, TestData.ElementBox(0)),
            TestData.Element(2, TestData.ElementBox(100))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(0);
        await Assert.That(report.DuplicateCount).IsEqualTo(0);
        await Assert.That(report.Clusters).IsEmpty();
        await Assert.That(report.ElementCount).IsEqualTo(2);
    }

    [Test]
    public async Task ElementsWithoutGeometry_AreExcludedFromMatchingButCountedInTheReport()
    {
        var elements = new[]
        {
            TestData.Element(1, TestData.ElementBox(0)),
            TestData.Element(2, Bounds3.Empty),
            TestData.Element(3, TestData.ElementBox(0))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ElementCount).IsEqualTo(3);
        await Assert.That(report.ElementsWithoutGeometry).IsEqualTo(1);
        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(2);
        await Assert.That(report.DuplicateCount).IsEqualTo(1);
    }

    [Test]
    public async Task SameHostWallOnly_SameKnownHost_Matches()
    {
        var report = DetectPair(firstHostId: 100, secondHostId: 100);

        await Assert.That(report.ClusterCount).IsEqualTo(1);
    }

    [Test]
    public async Task SameHostWallOnly_DifferentKnownHosts_DoNotMatch()
    {
        var report = DetectPair(firstHostId: 100, secondHostId: 200);

        await Assert.That(report.ClusterCount).IsEqualTo(0);
        await Assert.That(report.DuplicateCount).IsEqualTo(0);
    }

    [Test]
    public async Task SameHostWallOnly_UnknownHost_IsStillComparedByGeometry()
    {
        // A host that cannot be read (<= 0: no host, an in-place family) must not discard the pair.
        await Assert.That(DetectPair(100, 0).ClusterCount).IsEqualTo(1);
        await Assert.That(DetectPair(0, 100).ClusterCount).IsEqualTo(1);
        await Assert.That(DetectPair(0, 0).ClusterCount).IsEqualTo(1);
        await Assert.That(DetectPair(-1, 100).ClusterCount).IsEqualTo(1);
    }

    [Test]
    public async Task SameHostWallOnlyFalse_IgnoresTheHosts()
    {
        var report = DetectPair(firstHostId: 100, secondHostId: 200, sameHostWallOnly: false);

        await Assert.That(report.ClusterCount).IsEqualTo(1);
    }

    [Test]
    public async Task MixedDocument_GroupsAreNumberedAndOrderedByPrimaryId()
    {
        // Two separate duplicate groups (10/50 at x = 0, 30/40 at x = 100) and one unique element.
        var elements = new[]
        {
            TestData.Element(50, TestData.ElementBox(0)),
            TestData.Element(30, TestData.ElementBox(100)),
            TestData.Element(10, TestData.ElementBox(0)),
            TestData.Element(60, TestData.ElementBox(200)),
            TestData.Element(40, TestData.ElementBox(100))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ElementCount).IsEqualTo(5);
        await Assert.That(report.ClusterCount).IsEqualTo(2);
        await Assert.That(report.DuplicateCount).IsEqualTo(2);

        // Group 1 has the smallest primary id, group 2 comes next — regardless of the input order.
        await Assert.That(report.Clusters[0].Number).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(10L);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(2);

        await Assert.That(report.Clusters[1].Number).IsEqualTo(2);
        await Assert.That(report.Clusters[1].Primary.ElementId).IsEqualTo(30L);
        await Assert.That(report.Clusters[1].Members.Count).IsEqualTo(2);

        // The primary member is first, the rest follow by ascending id.
        await Assert.That(report.Clusters[0].Members[0].Element.ElementId).IsEqualTo(10L);
        await Assert.That(report.Clusters[0].Members[1].Element.ElementId).IsEqualTo(50L);
        await Assert.That(report.Clusters[1].Members[0].Element.ElementId).IsEqualTo(30L);
        await Assert.That(report.Clusters[1].Members[1].Element.ElementId).IsEqualTo(40L);
    }

    [Test]
    public async Task ShuffledInput_ProducesTheSameReport()
    {
        var ordered = new[]
        {
            TestData.Element(10, TestData.ElementBox(0)),
            TestData.Element(50, TestData.ElementBox(0)),
            TestData.Element(30, TestData.ElementBox(100)),
            TestData.Element(40, TestData.ElementBox(100)),
            TestData.Element(60, TestData.ElementBox(200))
        };
        var shuffled = new[]
        {
            TestData.Element(60, TestData.ElementBox(200)),
            TestData.Element(40, TestData.ElementBox(100)),
            TestData.Element(10, TestData.ElementBox(0)),
            TestData.Element(30, TestData.ElementBox(100)),
            TestData.Element(50, TestData.ElementBox(0))
        };

        var first = _detector.Detect(ordered, TestData.Options());
        var second = _detector.Detect(shuffled, TestData.Options());

        await Assert.That(second.ElementCount).IsEqualTo(first.ElementCount);
        await Assert.That(second.ClusterCount).IsEqualTo(first.ClusterCount);
        await Assert.That(second.DuplicateCount).IsEqualTo(first.DuplicateCount);
        await Assert.That(TestData.Describe(second)).IsEqualTo(TestData.Describe(first));
    }

    [Test]
    public async Task DuplicateMembers_ReportDeviationsFromThePrimaryElement()
    {
        var shift = UnitConverter.MillimetersToFeet(5);
        var wider = UnitConverter.MillimetersToFeet(3);
        var elements = new[]
        {
            TestData.Element(1, TestData.ElementBox(0)),
            TestData.Element(
                2,
                TestData.Box(
                    shift, 0, 0, TestData.ElementWidth + wider, TestData.ElementThickness, TestData.ElementHeight))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        var members = report.Clusters[0].Members;
        await AssertClose(members[1].CenterDeviationMm, 5);
        await AssertClose(members[1].SizeDeviationMm, 3);
        await Assert.That(members[1].OverlapPercent).IsGreaterThan(99.0);
        await Assert.That(members[1].OverlapPercent).IsLessThan(100.0);
        await AssertClose(members[1].Element.ElementId, 2);
    }

    [Test]
    public async Task EmptyInput_ReturnsAnEmptyReport()
    {
        var report = _detector.Detect(Array.Empty<ElementSnapshot>(), TestData.Options());

        await Assert.That(report.ElementCount).IsEqualTo(0);
        await Assert.That(report.ElementsWithoutGeometry).IsEqualTo(0);
        await Assert.That(report.ClusterCount).IsEqualTo(0);
        await Assert.That(report.DuplicateCount).IsEqualTo(0);
        await Assert.That(report.Clusters).IsEmpty();
    }

    [Test]
    public async Task SingleElement_ProducesAnEmptyReport()
    {
        var report = _detector.Detect(new[] { TestData.Element(1, TestData.ElementBox()) }, TestData.Options());

        await Assert.That(report.ElementCount).IsEqualTo(1);
        await Assert.That(report.ElementsWithoutGeometry).IsEqualTo(0);
        await Assert.That(report.ClusterCount).IsEqualTo(0);
        await Assert.That(report.DuplicateCount).IsEqualTo(0);
        await Assert.That(report.Clusters).IsEmpty();
    }

    [Test]
    public async Task ZeroTolerance_MatchesOnlyExactCopies()
    {
        var options = new DuplicateDetectionOptions { Tolerance = 0 };
        var elements = new[]
        {
            TestData.Element(1, TestData.ElementBox(0)),
            TestData.Element(2, TestData.ElementBox(0)),
            TestData.Element(3, TestData.ElementBox(UnitConverter.MillimetersToFeet(1)))
        };

        var report = _detector.Detect(elements, options);

        await Assert.That(report.ElementCount).IsEqualTo(3);
        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(2);
        await Assert.That(report.Clusters[0].Members[0].Element.ElementId).IsEqualTo(1L);
        await Assert.That(report.Clusters[0].Members[1].Element.ElementId).IsEqualTo(2L);
    }

    [Test]
    public async Task LargeSyntheticDocument_FindsOnlyThePlantedDuplicates()
    {
        // 800 elements on a 4 ft grid — far enough apart that no two neighbours can be duplicates — and
        // two elements copied onto their neighbours 5 mm away, the «элемент в элементе» case of the spec.
        const int gridWidth = 40;
        const int gridHeight = 20;
        const double spacing = 4.0;
        var shift = UnitConverter.MillimetersToFeet(5);

        var elements = new List<ElementSnapshot>(gridWidth * gridHeight + 2);
        for (var row = 0; row < gridHeight; row++)
            for (var column = 0; column < gridWidth; column++)
            {
                var id = row * gridWidth + column + 1;
                elements.Add(TestData.Element(id, TestData.ElementBox(column * spacing, row * spacing, 0)));
            }

        elements.Add(TestData.Element(9001, TestData.ElementBox(shift, 0, 0)));
        elements.Add(TestData.Element(9002, TestData.ElementBox(10 * spacing + shift, 7 * spacing, 0)));

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ElementCount).IsEqualTo(802);
        await Assert.That(report.ElementsWithoutGeometry).IsEqualTo(0);
        await Assert.That(report.ClusterCount).IsEqualTo(2);
        await Assert.That(report.DuplicateCount).IsEqualTo(2);
        await Assert.That(TestData.Describe(report)).IsEqualTo("1:1->1,9001;2:291->291,9002");
        await AssertClose(report.Clusters[0].Members[1].CenterDeviationMm, 5);
        await AssertClose(report.Clusters[1].Members[1].CenterDeviationMm, 5);
    }
}
