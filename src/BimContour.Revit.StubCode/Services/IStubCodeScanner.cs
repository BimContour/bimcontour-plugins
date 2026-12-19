using BimContour.Revit.StubCode.Core.Scanning;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.StubCode.Services;

/// <summary>
///     Reads the document and collects the elements that need the stub code: the instances that cannot
///     be shown in a 3D view (view-specific ones or the ones without a model bounding box), whose type
///     carries the configured string parameter. The scan only reads the model — it never starts a
///     transaction. The caller guarantees the Revit thread and a valid API context.
/// </summary>
public interface IStubCodeScanner
{
    /// <summary>
    ///     Scans every non-type element of <paramref name="document" /> and returns the ones that are
    ///     not visible in 3D together with the pass counters. <paramref name="progress" /> receives the
    ///     scan progress; an empty parameter name is not an error — the pass then reports every element
    ///     as «без параметра».
    /// </summary>
    StubScanResult Scan(
        Document document,
        string parameterName,
        Action<ProgressReport>? progress = null);
}
