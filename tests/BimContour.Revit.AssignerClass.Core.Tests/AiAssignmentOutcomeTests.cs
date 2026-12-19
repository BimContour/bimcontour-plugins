using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class AiAssignmentOutcomeTests
{
    [Test]
    public async Task EmptyOutcome_IsComplete()
    {
        var outcome = new AiAssignmentOutcome([], 0, 0, false);

        await Assert.That(outcome.Assignments.Count).IsEqualTo(0);
        await Assert.That(outcome.TotalElements).IsEqualTo(0);
        await Assert.That(outcome.ProcessedElements).IsEqualTo(0);
        await Assert.That(outcome.IsCancelled).IsFalse();
        await Assert.That(outcome.IsComplete).IsTrue();
    }

    [Test]
    public async Task FinishedRun_IsComplete()
    {
        ElementCodeAssignment?[] assignments =
        [
            new ElementCodeAssignment(1, "21.02.01"),
            new ElementCodeAssignment(2, null)
        ];

        var outcome = new AiAssignmentOutcome(assignments, 2, 2, false);

        await Assert.That(outcome.IsCancelled).IsFalse();
        await Assert.That(outcome.ProcessedElements).IsEqualTo(2);
        await Assert.That(outcome.IsComplete).IsTrue();
        await Assert.That(outcome.Assignments[0]).IsNotNull();
        await Assert.That(outcome.Assignments[0]!.Code).IsEqualTo("21.02.01");
        await Assert.That(outcome.Assignments[1]!.Code).IsNull();
    }

    [Test]
    public async Task StoppedRun_KeepsNullsForUnprocessedElements()
    {
        ElementCodeAssignment?[] assignments = [new ElementCodeAssignment(1, "21.02.01"), null];

        var outcome = new AiAssignmentOutcome(assignments, 2, 1, true);

        await Assert.That(outcome.IsCancelled).IsTrue();
        await Assert.That(outcome.IsComplete).IsFalse();
        await Assert.That(outcome.ProcessedElements).IsEqualTo(1);
        await Assert.That(outcome.TotalElements).IsEqualTo(2);
        await Assert.That(outcome.Assignments[0]!.Code).IsEqualTo("21.02.01");
        await Assert.That(outcome.Assignments[1]).IsNull();
    }

    [Test]
    public async Task NotCancelledButPartiallyProcessed_IsNotComplete()
    {
        ElementCodeAssignment?[] assignments = [new ElementCodeAssignment(1, null), null];

        var outcome = new AiAssignmentOutcome(assignments, 2, 1, false);

        await Assert.That(outcome.IsCancelled).IsFalse();
        await Assert.That(outcome.IsComplete).IsFalse();
    }

    [Test]
    public async Task CancelledAfterEveryElement_IsNotComplete()
    {
        ElementCodeAssignment?[] assignments = [new ElementCodeAssignment(1, "21.02.01")];

        var outcome = new AiAssignmentOutcome(assignments, 1, 1, true);

        await Assert.That(outcome.ProcessedElements).IsEqualTo(outcome.TotalElements);
        await Assert.That(outcome.IsCancelled).IsTrue();
        await Assert.That(outcome.IsComplete).IsFalse();
    }

    [Test]
    public async Task NullAssignments_Throw()
    {
        await Assert.That(() => new AiAssignmentOutcome(null!, 1, 1, false))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AssignmentsCountMismatchTotal_Throws()
    {
        await Assert.That(() => new AiAssignmentOutcome([], 1, 1, false))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task NegativeTotal_Throws()
    {
        await Assert.That(() => new AiAssignmentOutcome([], -1, 0, false))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task ProcessedAboveTotal_Throws()
    {
        await Assert.That(() => new AiAssignmentOutcome([new ElementCodeAssignment(1, null)], 1, 2, false))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task NegativeProcessed_Throws()
    {
        await Assert.That(() => new AiAssignmentOutcome([], 0, -1, false))
            .Throws<ArgumentOutOfRangeException>();
    }
}
