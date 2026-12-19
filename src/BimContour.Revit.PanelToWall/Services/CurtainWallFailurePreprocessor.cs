using Autodesk.Revit.DB;

namespace BimContour.Revit.PanelToWall.Services;

/// <summary>
///     Suppresses the transient warnings Revit raises while the grid lines and panels of a curtain
///     wall are rebuilt (the plugin shows no dialogs during a run) and turns real errors into a
///     rollback of the current curtain wall's transaction. Collected messages are logged by the
///     service.
/// </summary>
internal sealed class CurtainWallFailurePreprocessor : IFailuresPreprocessor
{
    /// <summary>Warning descriptions deleted during the transaction.</summary>
    public List<string> Warnings { get; } = new();

    /// <summary>Error descriptions that caused the rollback.</summary>
    public List<string> Errors { get; } = new();

    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        foreach (var message in failuresAccessor.GetFailureMessages())
        {
            var text = message.GetDescriptionText();
            if (message.GetSeverity() == FailureSeverity.Warning) Warnings.Add(text);
            else Errors.Add(text);
        }

        failuresAccessor.DeleteAllWarnings();
        return Errors.Count > 0
            ? FailureProcessingResult.ProceedWithRollBack
            : FailureProcessingResult.Continue;
    }
}
