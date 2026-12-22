using Autodesk.Revit.DB;

namespace BimContour.Revit.CurtainWallRounding.Services;

/// <summary>
///     Handles wall overlap warnings during rounding and rolls back transactions with errors.
/// </summary>
internal sealed class CurtainWallFailurePreprocessor : IFailuresPreprocessor
{
    /// <summary>Number of wall overlap warnings deleted during the transaction.</summary>
    public int OverlapWarnings { get; private set; }

    /// <summary>The first error that caused the rollback.</summary>
    public string? Error { get; private set; }

    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        foreach (var message in failuresAccessor.GetFailureMessages())
        {
            if (message.GetSeverity() != FailureSeverity.Warning)
            {
                Error = message.GetDescriptionText();
                return FailureProcessingResult.ProceedWithRollBack;
            }

            if (message.GetFailureDefinitionId() != BuiltInFailures.OverlapFailures.WallsOverlap) continue;
            failuresAccessor.DeleteWarning(message);
            OverlapWarnings++;
        }

        return FailureProcessingResult.Continue;
    }
}
