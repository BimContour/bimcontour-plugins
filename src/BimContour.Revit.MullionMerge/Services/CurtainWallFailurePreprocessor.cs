using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.MullionMerge.Services;

/// <summary>
///     Suppresses Revit warnings, resolves errors that offer a Revit resolution (for example
///     detaching stale joins after a grid line is removed) and rolls back only unresolved errors.
/// </summary>
internal sealed class CurtainWallFailurePreprocessor : IFailuresPreprocessor
{
    public List<string> Warnings { get; } = new();
    public List<string> Resolved { get; } = new();
    public List<string> Errors { get; } = new();

    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        var failures = failuresAccessor.GetFailureMessages();
        if (failures.Count == 0) return FailureProcessingResult.Continue;

        var resolvedAny = false;
        var unresolved = false;
        foreach (var message in failures)
        {
            var text = message.GetDescriptionText();
            if (message.GetSeverity() == FailureSeverity.Warning)
            {
                Warnings.Add(text);
                failuresAccessor.DeleteWarning(message);
                continue;
            }

            if (message.HasResolutions())
            {
                try
                {
                    failuresAccessor.ResolveFailure(message);
                    Resolved.Add(text);
                    resolvedAny = true;
                    continue;
                }
                catch (Exception)
                {
                    // Revit refused the resolution; the failure stays unresolved.
                }
            }

            Errors.Add(text);
            unresolved = true;
        }

        if (unresolved) return FailureProcessingResult.ProceedWithRollBack;
        return resolvedAny ? FailureProcessingResult.ProceedWithCommit : FailureProcessingResult.Continue;
    }
}
