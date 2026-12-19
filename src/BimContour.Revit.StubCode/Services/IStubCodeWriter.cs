using BimContour.Revit.StubCode.Core.Planning;
using BimContour.Revit.StubCode.Core.Results;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.StubCode.Services;

/// <summary>
///     Writes the planned stub code into the <em>type</em> parameters inside one transaction, so a
///     single Ctrl+Z undoes the whole run. The type object is shared by its instances: one write
///     stamps every element of the type. The caller guarantees the Revit thread and a valid API
///     context.
/// </summary>
public interface IStubCodeWriter
{
    /// <summary>
    ///     Performs every <see cref="StubCodePlan.Writes" /> entry of <paramref name="plan" /> and
    ///     returns the outcome per type id: written, overwritten, read-only, missing parameter or
    ///     failed. A failed type never aborts the rest of the run. An empty plan returns an empty
    ///     dictionary without opening a transaction.
    /// </summary>
    IReadOnlyDictionary<long, StubWriteOutcome> Write(
        Document document,
        StubCodePlan plan,
        string parameterName,
        Action<ProgressReport>? progress = null);
}
