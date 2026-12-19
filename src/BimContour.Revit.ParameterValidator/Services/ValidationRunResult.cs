using System;
using System.Collections.Generic;
using BimContour.Revit.ParameterValidator.Core.Validation;
using ElementRecord = BimContour.Revit.ParameterValidator.Core.Validation.ElementRecord;

namespace BimContour.Revit.ParameterValidator.Services;

/// <summary>
///     The outcome of one validation run: the per-element records, their aggregate, the non-blocking
///     warnings (table reading and unresolved categories) and the count of elements skipped by the
///     settings exclusions. Immutable.
/// </summary>
public sealed class ValidationRunResult
{
    /// <summary>
    ///     Creates the result. The validation service is the only producer in normal use.
    /// </summary>
    /// <param name="records">The validation records in the model order.</param>
    /// <param name="summary">The aggregate of the records.</param>
    /// <param name="warnings">The non-blocking warnings of the run.</param>
    /// <param name="excludedCount">The number of elements skipped by the settings exclusions.</param>
    /// <param name="tablePath">The path of the classifier table the run was validated against.</param>
    public ValidationRunResult(
        IReadOnlyList<ElementRecord> records,
        ValidationSummary summary,
        IReadOnlyList<string> warnings,
        int excludedCount,
        string tablePath)
    {
        Records = records ?? throw new ArgumentNullException(nameof(records));
        Summary = summary ?? throw new ArgumentNullException(nameof(summary));
        Warnings = warnings ?? throw new ArgumentNullException(nameof(warnings));
        ExcludedCount = excludedCount;
        TablePath = tablePath ?? string.Empty;
    }

    /// <summary>The validation records in the model order.</summary>
    public IReadOnlyList<ElementRecord> Records { get; }

    /// <summary>The aggregate of the records.</summary>
    public ValidationSummary Summary { get; }

    /// <summary>The non-blocking warnings of the run.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The number of elements skipped by the settings exclusions.</summary>
    public int ExcludedCount { get; }

    /// <summary>The path of the classifier table the run was validated against.</summary>
    public string TablePath { get; }
}
