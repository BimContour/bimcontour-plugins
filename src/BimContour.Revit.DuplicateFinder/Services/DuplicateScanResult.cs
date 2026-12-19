using BimContour.Revit.DuplicateFinder.Core.Detection;

namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     The outcome of one document scan: the duplicate groups and the document that produced them.
/// </summary>
public sealed class DuplicateScanResult
{
    /// <summary>Creates the scan result.</summary>
    /// <param name="report">The duplicate groups and the counters of the run.</param>
    /// <param name="documentKey">The <c>DocumentIdentity.Key</c> of the scanned document.</param>
    public DuplicateScanResult(DuplicateReport report, string documentKey)
    {
        Report = report ?? throw new ArgumentNullException(nameof(report));
        DocumentKey = documentKey ?? throw new ArgumentNullException(nameof(documentKey));
    }

    /// <summary>The duplicate groups and the counters of the run.</summary>
    public DuplicateReport Report { get; }

    /// <summary>The <c>DocumentIdentity.Key</c> of the document the elements were read from.</summary>
    public string DocumentKey { get; }
}
