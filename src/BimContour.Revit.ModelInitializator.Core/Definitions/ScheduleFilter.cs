using System;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     A filter applied to a schedule: a field, an operator and a comparison value.
/// </summary>
public sealed class ScheduleFilter
{
    /// <summary>
    ///     Creates the filter. Fails fast on an empty field name.
    /// </summary>
    public ScheduleFilter(string field, FilterOperator @operator, string value)
    {
        Field = string.IsNullOrWhiteSpace(field)
            ? throw new ArgumentException("Filter field is required", nameof(field))
            : field;
        Operator = @operator;
        Value = value ?? string.Empty;
    }

    public string Field { get; }

    public FilterOperator Operator { get; }

    public string Value { get; }
}
