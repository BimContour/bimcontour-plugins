using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Services;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Maps commit-time failures onto result rows: a type write is reported by Revit against the
///     type element, so every row of that type group must receive the reason as well.
/// </summary>
public sealed class FilterAssignerFailureMapperTests : RevitApiTest
{
    [Test]
    public async Task ErrorOnType_FailsEveryRowOfTheGroup()
    {
        var rows = new List<AssignmentResultRow> { Row(10), Row(11), Row(12) };
        var typeIds = new Dictionary<long, long> { [10] = 100, [11] = 100, [12] = 200 };
        var failures = new[] { new CollectedFailure(100, "Type value rejected", FailureSeverity.Error) };

        var mapped = FilterAssignerFailureMapper.Map(rows, failures, typeIds);

        await Assert.That(mapped[0].Status).IsEqualTo(AssignmentStatus.Failed);
        await Assert.That(mapped[1].Status).IsEqualTo(AssignmentStatus.Failed);
        await Assert.That(mapped[0].Reason).IsEqualTo("Type value rejected");
        await Assert.That(mapped[2].Status).IsEqualTo(AssignmentStatus.Applied);
        await Assert.That(mapped[2].Reason).IsNull();
    }

    [Test]
    public async Task WarningOnType_KeepsStatusAndAppendsReason()
    {
        var rows = new List<AssignmentResultRow> { Row(10), Row(11) };
        var typeIds = new Dictionary<long, long> { [10] = 100, [11] = 100 };
        var failures = new[] { new CollectedFailure(100, "Be careful", FailureSeverity.Warning) };

        var mapped = FilterAssignerFailureMapper.Map(rows, failures, typeIds);

        await Assert.That(mapped[0].Status).IsEqualTo(AssignmentStatus.Applied);
        await Assert.That(mapped[1].Status).IsEqualTo(AssignmentStatus.Applied);
        await Assert.That(mapped[0].Reason).IsEqualTo("Be careful");
        await Assert.That(mapped[1].Reason).IsEqualTo("Be careful");
    }

    [Test]
    public async Task FailureOnInstance_StillWinsOverTypeMapping()
    {
        var rows = new List<AssignmentResultRow> { Row(10) };
        var typeIds = new Dictionary<long, long> { [10] = 100 };
        var failures = new[] { new CollectedFailure(10, "Instance error", FailureSeverity.Error) };

        var mapped = FilterAssignerFailureMapper.Map(rows, failures, typeIds);

        await Assert.That(mapped[0].Status).IsEqualTo(AssignmentStatus.Failed);
        await Assert.That(mapped[0].Reason).IsEqualTo("Instance error");
    }

    private static AssignmentResultRow Row(long elementId) =>
        new(elementId, "Walls", "Wall", "Mark", AssignmentStatus.Applied);
}
