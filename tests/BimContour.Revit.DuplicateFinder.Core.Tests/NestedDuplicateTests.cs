using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Geometry;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

/// <summary>
///     The nested-code rule: a shared nested component and its parent are duplicates when both carry
///     the same non-empty classification code, because the quantity schedule lists the component as a
///     second record with the same code. The boxes may differ, so geometry alone does not catch it.
/// </summary>
public sealed class NestedDuplicateTests
{
    /// <summary><c>OST_StructuralFraming</c>: another category the nested rule must not be limited by.</summary>
    private const long BeamsCategoryId = -2001320;

    private const string BeamsCategoryName = "Несущие каркасы";

    private readonly DuplicateDetector _detector = new();

    /// <summary>An element box at the origin that is clearly smaller than <see cref="TestData.ElementBox" />.</summary>
    private static Bounds3 PanelBox() => TestData.Box(0, 0, 0, 1.0, 0.2, 6.0);

    private static ElementSnapshot Parent(long id, string code) =>
        TestData.Element(id, TestData.ElementBox(0), classificationCode: code);

    private static ElementSnapshot Child(long id, long parentId, string code) =>
        TestData.Element(id, PanelBox(), superComponentId: parentId, classificationCode: code);

    [Test]
    public async Task NestedComponentWithParentCode_IsADuplicateEvenWhenBoxesDiffer()
    {
        var report = _detector.Detect(
            new[] { Parent(100, "12.03"), Child(200, parentId: 100, "12.03") },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.NestedClusterCount).IsEqualTo(1);
        await Assert.That(report.DuplicateCount).IsEqualTo(1);

        var cluster = report.Clusters[0];
        await Assert.That(cluster.Kind).IsEqualTo(DuplicateKind.Nested);
        await Assert.That(cluster.IsNested).IsTrue();
        await Assert.That(cluster.Primary.ElementId).IsEqualTo(100L);
        await Assert.That(string.Join(",", TestData.MemberIds(cluster))).IsEqualTo("100,200");

        // The parent is the kept element even though the child may have a smaller id.
        var reordered = _detector.Detect(
            new[]
            {
                Parent(300, "12.03"),
                TestData.Element(100, PanelBox(), superComponentId: 300, classificationCode: "12.03")
            },
            TestData.Options());
        await Assert.That(reordered.Clusters[0].Primary.ElementId).IsEqualTo(300L);
        await Assert.That(reordered.Clusters[0].Members[0].IsPrimary).IsTrue();
        await Assert.That(reordered.Clusters[0].Members[1].IsPrimary).IsFalse();
    }

    [Test]
    public async Task NestedPairOfDifferentCategories_IsStillADuplicate()
    {
        // The nested-code rule compares codes, not categories: a shared nested component may belong to
        // another category than its parent and is still scheduled as a second record with the same code.
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(100, TestData.ElementBox(0), classificationCode: "12.03"),
                TestData.Element(
                    200,
                    PanelBox(),
                    superComponentId: 100,
                    classificationCode: "12.03",
                    categoryId: BeamsCategoryId,
                    categoryName: BeamsCategoryName)
            },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.NestedClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Kind).IsEqualTo(DuplicateKind.Nested);
        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(100L);
    }

    [Test]
    public async Task NestedComponentWithDifferentCode_IsNotADuplicate()
    {
        var report = _detector.Detect(
            new[] { Parent(100, "12.03"), Child(200, parentId: 100, "12.04") },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(0);
    }

    [Test]
    public async Task NestedComponentWithoutCode_IsNotADuplicate()
    {
        var report = _detector.Detect(
            new[] { Parent(100, ""), Child(200, parentId: 100, "") },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(0);
    }

    [Test]
    public async Task NestedComponentWithUntrimmedCode_MatchesAfterTrimming()
    {
        // ElementSnapshot stores the code trimmed; the comparison itself is case-insensitive.
        var report = _detector.Detect(
            new[] { Parent(100, " 12.03 "), Child(200, parentId: 100, "12.03") },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Kind).IsEqualTo(DuplicateKind.Nested);
    }

    [Test]
    public async Task NestedRuleCanBeDisabled()
    {
        var options = TestData.Options();
        options.DetectNestedByCode = false;

        var report = _detector.Detect(
            new[] { Parent(100, "12.03"), Child(200, parentId: 100, "12.03") },
            options);

        await Assert.That(report.ClusterCount).IsEqualTo(0);
    }

    [Test]
    public async Task ParentWithTwoNestedComponents_IsOneGroupOfThree()
    {
        var report = _detector.Detect(
            new[]
            {
                Parent(100, "999"),
                Child(200, parentId: 100, "999"),
                Child(300, parentId: 100, "999")
            },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.NestedClusterCount).IsEqualTo(1);
        await Assert.That(report.DuplicateCount).IsEqualTo(2);

        var cluster = report.Clusters[0];
        await Assert.That(cluster.Members.Count).IsEqualTo(3);
        await Assert.That(cluster.Primary.ElementId).IsEqualTo(100L);
        await Assert.That(string.Join(",", TestData.MemberIds(cluster))).IsEqualTo("100,200,300");
    }

    [Test]
    public async Task CoincidentNestedPair_IsReportedOnceAsNested()
    {
        // Both rules would match this pair: it must still be one group, reported as nested.
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(100, TestData.ElementBox(0), classificationCode: "12.03"),
                TestData.Element(200, TestData.ElementBox(0), superComponentId: 100, classificationCode: "12.03")
            },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Kind).IsEqualTo(DuplicateKind.Nested);
        await Assert.That(report.Clusters[0].Members.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ExcludedCode_DoesNotMakeNestedPairADuplicate()
    {
        var options = TestData.Options();
        options.ExcludedCodes = new[] { "999" };

        var report = _detector.Detect(
            new[] { Parent(100, "999"), Child(200, parentId: 100, "999") },
            options);

        await Assert.That(report.ClusterCount).IsEqualTo(0);
    }

    [Test]
    public async Task ExcludedCode_IsComparedCaseInsensitivelyAndTrimmed()
    {
        var options = TestData.Options();
        options.ExcludedCodes = new[] { " 999 " };

        var report = _detector.Detect(
            new[]
            {
                TestData.Element(100, TestData.ElementBox(0), classificationCode: "999"),
                TestData.Element(200, PanelBox(), superComponentId: 100, classificationCode: "999")
            },
            options);

        await Assert.That(report.ClusterCount).IsEqualTo(0);
    }

    [Test]
    public async Task ExcludedCode_DoesNotSuppressGeometricDuplicates()
    {
        // The exclusion list belongs to the nested-code rule: coincident elements are still reported,
        // whatever code they carry. This pair is also a nested one, but its code is excluded, so it is
        // reported by the geometry rule.
        var options = TestData.Options();
        options.ExcludedCodes = new[] { "999" };

        var report = _detector.Detect(
            new[]
            {
                TestData.Element(100, TestData.ElementBox(0), classificationCode: "999"),
                TestData.Element(200, TestData.ElementBox(0), superComponentId: 100, classificationCode: "999")
            },
            options);

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Kind).IsEqualTo(DuplicateKind.Geometry);
    }

    [Test]
    public async Task NonExcludedCode_IsStillReported()
    {
        var options = TestData.Options();
        options.ExcludedCodes = new[] { "999" };

        var report = _detector.Detect(
            new[] { Parent(100, "12.03"), Child(200, parentId: 100, "12.03") },
            options);

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.NestedClusterCount).IsEqualTo(1);
    }

    [Test]
    public async Task NestedChildWhoseParentIsNotInTheInput_IsNotADuplicate()
    {
        var report = _detector.Detect(
            new[] { Child(200, parentId: 999, "12.03") },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(0);
    }
}
