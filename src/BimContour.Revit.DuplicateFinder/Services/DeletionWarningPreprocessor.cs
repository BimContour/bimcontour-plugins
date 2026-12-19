namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     Removes Revit warnings raised while the duplicate-deletion transaction commits and remembers
///     their texts. Without it a warning would block the transaction waiting for a dialog while the
///     external event holds the Revit thread; errors are left for Revit's standard handling, so a
///     failed deletion rolls the transaction back instead of resolving silently.
/// </summary>
internal sealed class DeletionWarningPreprocessor : IFailuresPreprocessor
{
    private const int MaxCollectedWarnings = 5;
    private readonly List<string> _warnings = new();

    /// <summary>Warnings deleted during the transaction commit.</summary>
    public int WarningCount { get; private set; }

    /// <summary>The first collected warning texts, separated by « | ».</summary>
    public string Describe() => string.Join(" | ", _warnings);

    /// <inheritdoc />
    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        foreach (var message in failuresAccessor.GetFailureMessages())
        {
            if (message.GetSeverity() != FailureSeverity.Warning) continue;

            WarningCount++;
            if (_warnings.Count < MaxCollectedWarnings) _warnings.Add(message.GetDescriptionText());
            failuresAccessor.DeleteWarning(message);
        }

        return FailureProcessingResult.Continue;
    }
}
