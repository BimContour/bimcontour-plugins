using BimContour.Revit.DuplicateFinder.Core.Detection;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

/// <summary>
///     Choosing the group's primary element when the classification code is filled on only one
///     element: by default the filled-code element is kept (among readable ids).
/// </summary>
public sealed class PrimaryPreferenceTests
{
    private readonly DuplicateDetector _detector = new();

    [Test]
    public async Task PairWithOneFilledCode_ChoosesTheFilledCodeElementAsPrimary()
    {
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(10, TestData.ElementBox(0)),
                TestData.Element(20, TestData.ElementBox(0), classificationCode: "12.03")
            },
            TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        var cluster = report.Clusters[0];
        await Assert.That(cluster.Primary.ElementId).IsEqualTo(20L);
        await Assert.That(string.Join(",", TestData.MemberIds(cluster))).IsEqualTo("20,10");
        await Assert.That(cluster.Members[0].IsPrimary).IsTrue();
        await Assert.That(cluster.Members[1].IsPrimary).IsFalse();
    }

    [Test]
    public async Task FilledCodePreference_CanBeDisabled()
    {
        var options = TestData.Options();
        options.PreferFilledCodeAsPrimary = false;

        var report = _detector.Detect(
            new[]
            {
                TestData.Element(10, TestData.ElementBox(0)),
                TestData.Element(20, TestData.ElementBox(0), classificationCode: "12.03")
            },
            options);

        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(10L);
        await Assert.That(string.Join(",", TestData.MemberIds(report.Clusters[0]))).IsEqualTo("10,20");
    }

    [Test]
    public async Task WhenBothCodesAreFilled_SmallestReadableIdRemainsPrimary()
    {
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(10, TestData.ElementBox(0), classificationCode: "12.03"),
                TestData.Element(20, TestData.ElementBox(0), classificationCode: "12.04")
            },
            TestData.Options());

        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(10L);
    }

    [Test]
    public async Task WhenCodesAreEmpty_SmallestReadableIdRemainsPrimary()
    {
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(20, TestData.ElementBox(0)),
                TestData.Element(10, TestData.ElementBox(0))
            },
            TestData.Options());

        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(10L);
    }

    [Test]
    public async Task FilledCodeOnUnreadableNegativeId_DoesNotOutrankReadableId()
    {
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(-10, TestData.ElementBox(0), classificationCode: "12.03"),
                TestData.Element(5, TestData.ElementBox(0))
            },
            TestData.Options());

        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(5L);
        await Assert.That(string.Join(",", TestData.MemberIds(report.Clusters[0]))).IsEqualTo("5,-10");
    }

    [Test]
    public async Task NegativeOnlyGroupWithOneFilledCode_ChoosesTheFilledCodeElement()
    {
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(-20, TestData.ElementBox(0)),
                TestData.Element(-10, TestData.ElementBox(0), classificationCode: "12.03")
            },
            TestData.Options());

        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(-10L);
        await Assert.That(string.Join(",", TestData.MemberIds(report.Clusters[0]))).IsEqualTo("-10,-20");
    }

    [Test]
    public async Task NestedGroupStillKeepsTheParentEvenWithFilledCodePreference()
    {
        var report = _detector.Detect(
            new[]
            {
                TestData.Element(100, TestData.ElementBox(0), classificationCode: "12.03"),
                TestData.Element(200, TestData.ElementBox(0), superComponentId: 100, classificationCode: "12.03")
            },
            TestData.Options());

        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(100L);
    }
}
