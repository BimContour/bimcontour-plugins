using System;
using BimContour.Revit.StubCode.Core.Scanning;

namespace BimContour.Revit.StubCode.Core.Planning;

/// <summary>One planned element: the candidate and the action decided for its type.</summary>
public sealed class StubPlanRow
{
    /// <summary>Creates the planned row.</summary>
    /// <param name="candidate">The empty element to write the code to.</param>
    /// <param name="action">What the plan does with the element type.</param>
    public StubPlanRow(StubCandidate candidate, StubPlanAction action)
    {
        Candidate = candidate ?? throw new ArgumentNullException(nameof(candidate));
        Action = action;
    }

    /// <summary>The empty element to write the code to.</summary>
    public StubCandidate Candidate { get; }

    /// <summary>What the plan does with the element type.</summary>
    public StubPlanAction Action { get; }
}
