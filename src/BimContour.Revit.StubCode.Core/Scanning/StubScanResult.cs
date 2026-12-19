using System;
using System.Collections.Generic;

namespace BimContour.Revit.StubCode.Core.Scanning;

/// <summary>
///     The outcome of the model scan: the empty elements found and the counters of the elements the
///     scan skipped — elements without a type, without the code parameter and with unreadable
///     geometry.
/// </summary>
public sealed class StubScanResult
{
    /// <summary>Creates the scan result.</summary>
    /// <param name="candidates">The empty elements found by the scan.</param>
    /// <param name="elementsScanned">The total number of elements the scan looked at.</param>
    /// <param name="elementsWithoutType">The number of elements without a type.</param>
    /// <param name="elementsWithoutParameter">The number of elements whose type has no code parameter.</param>
    /// <param name="elementsUnreadable">The number of elements whose geometry could not be read.</param>
    public StubScanResult(
        IReadOnlyList<StubCandidate> candidates,
        int elementsScanned,
        int elementsWithoutType,
        int elementsWithoutParameter,
        int elementsUnreadable)
    {
        Candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        ElementsScanned = elementsScanned;
        ElementsWithoutType = elementsWithoutType;
        ElementsWithoutParameter = elementsWithoutParameter;
        ElementsUnreadable = elementsUnreadable;
    }

    /// <summary>The empty elements found by the scan.</summary>
    public IReadOnlyList<StubCandidate> Candidates { get; }

    /// <summary>The total number of elements the scan looked at.</summary>
    public int ElementsScanned { get; }

    /// <summary>The number of elements without a type.</summary>
    public int ElementsWithoutType { get; }

    /// <summary>The number of elements whose type has no code parameter.</summary>
    public int ElementsWithoutParameter { get; }

    /// <summary>The number of elements whose geometry could not be read.</summary>
    public int ElementsUnreadable { get; }

    /// <summary>The empty scan: no candidates and zero counters.</summary>
    public static StubScanResult Empty { get; } = new(Array.Empty<StubCandidate>(), 0, 0, 0, 0);
}
