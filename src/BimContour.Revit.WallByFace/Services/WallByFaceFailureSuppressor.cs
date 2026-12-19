using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Failure preprocessor of the WallByFace transactions: Revit warnings are deleted and errors with
///     a Revit resolution are resolved — the same result the user gets by pressing «ОК» in the failure
///     dialog — so Revit retries the commit instead of cancelling the transaction.
/// </summary>
/// <remarks>
///     <para>
///         Without the preprocessor Revit stops the commit on the first warning: the modal dialog opens
///         over the progress window, the operation looks frozen, and cancelling the dialog rolls the
///         transaction back, so the walls of the element never reach the model. The preprocessor behaves
///         like the «ОК» button: it deletes warnings, resolves errors and returns
///         <c>ProceedWithCommit</c> so Revit repeats the commit.
///     </para>
///     <para>
///         An error without a Revit resolution cannot be suppressed — Revit will not commit a transaction
///         that still has one. Such an error, document corruption included, is recorded in
///         <see cref="Messages" /> and the transaction is rolled back silently
///         (<c>ClearAfterRollback</c>) instead of showing a dialog; the caller reports the reason in the
///         result row.
///     </para>
/// </remarks>
internal sealed class WallByFaceFailureSuppressor : IFailuresPreprocessor
{
    private readonly List<string> _messages = new();
    private readonly Microsoft.Extensions.Logging.ILogger? _logger;

    /// <summary>Creates the suppressor, optionally with a log for the unresolved failure details.</summary>
    /// <param name="logger">The plugin log; a null logger only collects the user-facing messages.</param>
    public WallByFaceFailureSuppressor(Microsoft.Extensions.Logging.ILogger? logger = null)
    {
        _logger = logger;
    }

    /// <summary>The failures that could not be resolved; empty when every failure was handled.</summary>
    public IReadOnlyList<string> Messages => _messages;

    /// <inheritdoc />
    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        var failures = failuresAccessor.GetFailureMessages();
        if (failures.Count == 0) return FailureProcessingResult.Continue;

        var unresolved = false;
        foreach (var message in failures)
        {
            if (message.GetSeverity() == FailureSeverity.Warning)
            {
                failuresAccessor.DeleteWarning(message);
                continue;
            }

            if (message.HasResolutions())
            {
                try
                {
                    failuresAccessor.ResolveFailure(message);
                    continue;
                }
                catch (Exception)
                {
                    // Revit refused the resolution — the failure stays and the commit cannot pass it.
                }
            }

            RecordMessage(message);
            unresolved = true;
        }

        if (!unresolved) return FailureProcessingResult.ProceedWithCommit;

        // Revit cannot commit with a failure still posted: roll back silently instead of showing the
        // failure dialog, and let the caller report the recorded reason in the result row.
        var options = failuresAccessor.GetFailureHandlingOptions();
        options.SetClearAfterRollback(true);
        failuresAccessor.SetFailureHandlingOptions(options);
        return FailureProcessingResult.ProceedWithRollBack;
    }

    private void RecordMessage(FailureMessageAccessor message)
    {
        string text;
        try
        {
            text = message.GetDescriptionText();
        }
        catch (Exception)
        {
            // A message that cannot be read is not worth failing the run over.
            return;
        }

        if (string.IsNullOrWhiteSpace(text) || _messages.Contains(text)) return;
        _messages.Add(text);

        _logger?.LogWarning(
            "WallByFace: Revit отклонил коммит прогона: {FailureId} «{Description}», элементы: {ElementIds}.",
            message.GetFailureDefinitionId().Guid,
            text,
            DescribeElements(message));
    }

    private static string DescribeElements(FailureMessageAccessor message)
    {
        try
        {
            var ids = message.GetFailingElementIds();
            return ids is null || ids.Count == 0
                ? "—"
                : string.Join(",", ids.Select(id => ElementIdCompat.ToLong(id).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        catch (Exception)
        {
            return "?";
        }
    }
}
