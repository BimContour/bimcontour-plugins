using System;

namespace BimContour.Revit.ModelComparer.Core.Parameters;

/// <summary>
///     One required parameter of a matched element pair: the trimmed value in both models and
///     whether it changed. The comparison is ordinal after the trim: the case matters.
/// </summary>
public sealed class ParameterComparisonValue
{
    /// <summary>Creates the compared value of one parameter.</summary>
    /// <param name="parameterName">The parameter name.</param>
    /// <param name="originalValue">The value in the old model; <see langword="null" /> and whitespace are stored as empty.</param>
    /// <param name="modifiedValue">The value in the new model; <see langword="null" /> and whitespace are stored as empty.</param>
    /// <exception cref="ArgumentNullException">The parameter name is <see langword="null" />.</exception>
    public ParameterComparisonValue(string parameterName, string? originalValue, string? modifiedValue)
    {
        ParameterName = parameterName ?? throw new ArgumentNullException(nameof(parameterName));
        OriginalValue = originalValue?.Trim() ?? string.Empty;
        ModifiedValue = modifiedValue?.Trim() ?? string.Empty;
        IsChanged = !string.Equals(OriginalValue, ModifiedValue, StringComparison.Ordinal);
    }

    /// <summary>The parameter name.</summary>
    public string ParameterName { get; }

    /// <summary>The trimmed value in the old model; empty when the parameter is not filled.</summary>
    public string OriginalValue { get; }

    /// <summary>The trimmed value in the new model; empty when the parameter is not filled.</summary>
    public string ModifiedValue { get; }

    /// <summary>Whether the trimmed values differ; two empty values do not change.</summary>
    public bool IsChanged { get; }
}
