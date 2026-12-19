using System;
using System.Collections.Generic;
using BimContour.Revit.StubCode.Core.Scanning;

namespace BimContour.Revit.StubCode.Core.Planning;

/// <summary>
///     The write plan of the scan: one row per empty element and one write per type that needs the
///     stub code. The counters are computed once in the constructor, so the UI reads them in O(1).
/// </summary>
public sealed class StubCodePlan
{
    /// <summary>Creates the plan.</summary>
    /// <param name="scan">The scan the plan was built for.</param>
    /// <param name="rows">One row per empty element, in the scan order.</param>
    /// <param name="writes">One write per type that gets the stub code, in the order of the first appearance.</param>
    public StubCodePlan(StubScanResult scan, IReadOnlyList<StubPlanRow> rows, IReadOnlyList<StubCodeTypeWrite> writes)
    {
        Scan = scan ?? throw new ArgumentNullException(nameof(scan));
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        Writes = writes ?? throw new ArgumentNullException(nameof(writes));

        var typeIds = new HashSet<long>();
        var writeElements = 0;
        var overwriteElements = 0;
        var unchangedElements = 0;
        var keepExistingElements = 0;
        var readOnlyElements = 0;

        foreach (var row in rows)
        {
            typeIds.Add(row.Candidate.TypeId);
            switch (row.Action)
            {
                case StubPlanAction.Write:
                    writeElements++;
                    break;
                case StubPlanAction.Overwrite:
                    overwriteElements++;
                    break;
                case StubPlanAction.Unchanged:
                    unchangedElements++;
                    break;
                case StubPlanAction.KeepExisting:
                    keepExistingElements++;
                    break;
                case StubPlanAction.ReadOnly:
                    readOnlyElements++;
                    break;
            }
        }

        var writeTypes = 0;
        var overwriteTypes = 0;
        foreach (var write in writes)
        {
            if (write.Action == StubPlanAction.Write) writeTypes++;
            if (write.Action == StubPlanAction.Overwrite) overwriteTypes++;
        }

        Elements = rows.Count;
        Types = typeIds.Count;
        WriteTypes = writeTypes;
        OverwriteTypes = overwriteTypes;
        WriteElements = writeElements;
        OverwriteElements = overwriteElements;
        UnchangedElements = unchangedElements;
        KeepExistingElements = keepExistingElements;
        ReadOnlyElements = readOnlyElements;
    }

    /// <summary>The scan the plan was built for.</summary>
    public StubScanResult Scan { get; }

    /// <summary>One row per empty element, in the scan order.</summary>
    public IReadOnlyList<StubPlanRow> Rows { get; }

    /// <summary>One write per type that gets the stub code, in the order of the first appearance.</summary>
    public IReadOnlyList<StubCodeTypeWrite> Writes { get; }

    /// <summary>The number of empty elements, i.e. the number of plan rows.</summary>
    public int Elements { get; }

    /// <summary>The number of distinct element types among the plan rows.</summary>
    public int Types { get; }

    /// <summary>The number of types that get the stub code into an empty parameter.</summary>
    public int WriteTypes { get; }

    /// <summary>The number of types whose non-empty parameter is overwritten with the stub code.</summary>
    public int OverwriteTypes { get; }

    /// <summary>The number of elements whose type parameter is written.</summary>
    public int WriteElements { get; }

    /// <summary>The number of elements whose type parameter is overwritten.</summary>
    public int OverwriteElements { get; }

    /// <summary>The number of elements whose type already holds the stub code.</summary>
    public int UnchangedElements { get; }

    /// <summary>The number of elements whose type already holds another code; the overwrite mode is off.</summary>
    public int KeepExistingElements { get; }

    /// <summary>The number of elements whose type parameter is read-only.</summary>
    public int ReadOnlyElements { get; }
}
