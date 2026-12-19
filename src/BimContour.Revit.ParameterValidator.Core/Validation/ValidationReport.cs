using System;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     The result of one validation run: the per-element records and their aggregate.
/// </summary>
public sealed class ValidationReport
{
    /// <summary>
    ///     Creates the report. The validation engine is the only producer in normal use.
    /// </summary>
    public ValidationReport(IReadOnlyList<ElementRecord> records, ValidationSummary summary)
    {
        Records = records ?? throw new ArgumentNullException(nameof(records));
        Summary = summary ?? throw new ArgumentNullException(nameof(summary));
    }

    /// <summary>The validation results in the input element order.</summary>
    public IReadOnlyList<ElementRecord> Records { get; }

    /// <summary>The aggregate of the records.</summary>
    public ValidationSummary Summary { get; }
}
