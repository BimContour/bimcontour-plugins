using BimContour.Revit.FilterAssigner.Core.Definitions;

namespace BimContour.Revit.FilterAssigner.Core.Tests;

public sealed class AssignmentResultTests
{
    private static AssignmentResultRow Row(AssignmentStatus status)
    {
        return new AssignmentResultRow(1, "Стены", "Стена", "Марка", status);
    }

    [Test]
    public async Task StatusCounters_CountMatchingRows()
    {
        var result = new AssignmentResult(
            new[]
            {
                Row(AssignmentStatus.Applied),
                Row(AssignmentStatus.Applied),
                Row(AssignmentStatus.Converted),
                Row(AssignmentStatus.Unchanged),
                Row(AssignmentStatus.WrittenToType),
                Row(AssignmentStatus.MissingParameter),
                Row(AssignmentStatus.ReadOnly),
                Row(AssignmentStatus.Failed)
            },
            totalMatched: 12,
            excludedCount: 3);

        await Assert.That(result.Rows.Count).IsEqualTo(8);
        await Assert.That(result.TotalMatched).IsEqualTo(12);
        await Assert.That(result.ExcludedCount).IsEqualTo(3);
        await Assert.That(result.AppliedCount).IsEqualTo(2);
        await Assert.That(result.ConvertedCount).IsEqualTo(1);
        await Assert.That(result.UnchangedCount).IsEqualTo(1);
        await Assert.That(result.WrittenToTypeCount).IsEqualTo(1);
        await Assert.That(result.MissingParameterCount).IsEqualTo(1);
        await Assert.That(result.ReadOnlyCount).IsEqualTo(1);
        await Assert.That(result.FailedCount).IsEqualTo(1);
    }

    [Test]
    public async Task EmptyRows_HaveZeroCounters()
    {
        var result = new AssignmentResult(Array.Empty<AssignmentResultRow>(), totalMatched: 0, excludedCount: 0);

        await Assert.That(result.AppliedCount).IsEqualTo(0);
        await Assert.That(result.ConvertedCount).IsEqualTo(0);
        await Assert.That(result.UnchangedCount).IsEqualTo(0);
        await Assert.That(result.WrittenToTypeCount).IsEqualTo(0);
        await Assert.That(result.MissingParameterCount).IsEqualTo(0);
        await Assert.That(result.ReadOnlyCount).IsEqualTo(0);
        await Assert.That(result.FailedCount).IsEqualTo(0);
    }

    [Test]
    public async Task Row_KeepsReason()
    {
        var row = new AssignmentResultRow(5, "Стены", "Стена", "Марка", AssignmentStatus.Failed, "Bad value");

        await Assert.That(row.ElementId).IsEqualTo(5);
        await Assert.That(row.Category).IsEqualTo("Стены");
        await Assert.That(row.ElementName).IsEqualTo("Стена");
        await Assert.That(row.ParameterName).IsEqualTo("Марка");
        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.Failed);
        await Assert.That(row.Reason).IsEqualTo("Bad value");
    }

    [Test]
    public async Task Constructor_NullRows_Throws()
    {
        await Assert.That(() => new AssignmentResult(null!, 0, 0)).Throws<ArgumentNullException>();
    }
}
