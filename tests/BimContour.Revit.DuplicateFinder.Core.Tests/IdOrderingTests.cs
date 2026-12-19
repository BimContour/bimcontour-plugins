using BimContour.Revit.DuplicateFinder.Core.Detection;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

/// <summary>
///     The report ordering on Revit 2022/2023, where ids above the int32 range are read as negative
///     longs: the readable ids must stay first, so the «Основной» element is always a selectable one.
/// </summary>
public sealed class IdOrderingTests
{
    private readonly DuplicateDetector _detector = new();

    [Test]
    public async Task NegativeIdsSortAfterReadableOnesInThePrimaryAndMemberOrder()
    {
        var elements = new[]
        {
            TestData.Element(-2_147_483_647L, TestData.ElementBox(0)),
            TestData.Element(5, TestData.ElementBox(0)),
            TestData.Element(3, TestData.ElementBox(0))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);

        var cluster = report.Clusters[0];
        await Assert.That(cluster.Primary.ElementId).IsEqualTo(3L);
        await Assert.That(string.Join(",", TestData.MemberIds(cluster))).IsEqualTo("3,5,-2147483647");
        await Assert.That(cluster.Members[0].IsPrimary).IsTrue();
        await Assert.That(cluster.Members[1].IsPrimary).IsFalse();
        await Assert.That(cluster.Members[2].IsPrimary).IsFalse();
    }

    [Test]
    public async Task ClustersAreNumberedByReadablePrimaryIdsBeforeNegativeOnes()
    {
        var elements = new[]
        {
            TestData.Element(-10, TestData.ElementBox(0)),
            TestData.Element(-20, TestData.ElementBox(0)),
            TestData.Element(2, TestData.ElementBox(100)),
            TestData.Element(1, TestData.ElementBox(100))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(2);

        // The readable group is number 1 even though its ids are larger than the negative ones.
        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(1L);
        await Assert.That(string.Join(",", TestData.MemberIds(report.Clusters[0]))).IsEqualTo("1,2");

        await Assert.That(report.Clusters[1].Primary.ElementId).IsEqualTo(-20L);
        await Assert.That(string.Join(",", TestData.MemberIds(report.Clusters[1]))).IsEqualTo("-20,-10");
    }

    [Test]
    public async Task NegativeOnlyGroupStillHasADeterministicPrimary()
    {
        var elements = new[]
        {
            TestData.Element(-300, TestData.ElementBox(0)),
            TestData.Element(-100, TestData.ElementBox(0)),
            TestData.Element(-200, TestData.ElementBox(0))
        };

        var report = _detector.Detect(elements, TestData.Options());

        await Assert.That(report.ClusterCount).IsEqualTo(1);
        await Assert.That(report.Clusters[0].Primary.ElementId).IsEqualTo(-300L);
        await Assert.That(string.Join(",", TestData.MemberIds(report.Clusters[0]))).IsEqualTo("-300,-200,-100");
    }
}
