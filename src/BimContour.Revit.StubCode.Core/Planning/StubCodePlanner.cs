using System;
using System.Collections.Generic;
using BimContour.Revit.StubCode.Core.Scanning;

namespace BimContour.Revit.StubCode.Core.Planning;

/// <summary>
///     The write plan of the scan. The decision is made once per type — by its first appearance — so
///     every element of a type receives the same action and the type parameter is written once:
///     a read-only parameter is kept, an empty one is filled, the stub code is unchanged, and a
///     non-empty one is overwritten only when the overwrite mode is on.
/// </summary>
public static class StubCodePlanner
{
    /// <summary>Builds the plan of the scan.</summary>
    /// <param name="scan">The scan to plan.</param>
    /// <param name="stubCode">The stub code to write; trimmed, must not be empty.</param>
    /// <param name="overwriteExisting">Whether a non-empty type code is overwritten with the stub code.</param>
    /// <returns>The plan: one row per candidate and one write per type that needs the stub code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scan" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="stubCode" /> is empty or whitespace.</exception>
    public static StubCodePlan Plan(StubScanResult scan, string stubCode, bool overwriteExisting)
    {
        if (scan is null) throw new ArgumentNullException(nameof(scan));
        if (string.IsNullOrWhiteSpace(stubCode)) throw new ArgumentException("Код-заглушка не задан", nameof(stubCode));

        var code = stubCode.Trim();
        var typeActions = new Dictionary<long, StubPlanAction>();
        var typeOrder = new List<long>();
        var typeCurrentCodes = new Dictionary<long, string?>();
        var rows = new List<StubPlanRow>(scan.Candidates.Count);

        foreach (var candidate in scan.Candidates)
        {
            if (!typeActions.TryGetValue(candidate.TypeId, out var action))
            {
                action = Decide(candidate, code, overwriteExisting);
                typeActions.Add(candidate.TypeId, action);
                typeOrder.Add(candidate.TypeId);
                typeCurrentCodes.Add(candidate.TypeId, candidate.CurrentCode);
            }

            rows.Add(new StubPlanRow(candidate, action));
        }

        var writes = new List<StubCodeTypeWrite>();
        foreach (var typeId in typeOrder)
        {
            var action = typeActions[typeId];
            if (action != StubPlanAction.Write && action != StubPlanAction.Overwrite) continue;

            typeCurrentCodes.TryGetValue(typeId, out var currentCode);
            writes.Add(new StubCodeTypeWrite(typeId, currentCode, action, code));
        }

        return new StubCodePlan(scan, rows, writes);
    }

    private static StubPlanAction Decide(StubCandidate candidate, string code, bool overwriteExisting)
    {
        if (!candidate.IsWritable) return StubPlanAction.ReadOnly;

        var currentCode = candidate.CurrentCode?.Trim();
        if (string.Equals(currentCode, code, StringComparison.Ordinal)) return StubPlanAction.Unchanged;
        if (string.IsNullOrEmpty(currentCode)) return StubPlanAction.Write;
        return overwriteExisting ? StubPlanAction.Overwrite : StubPlanAction.KeepExisting;
    }
}
