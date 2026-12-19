using System;
using System.Globalization;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Writes the target level's value into one element's parameter, checking the parameter storage
///     type first; reports every outcome as an element result.
/// </summary>
internal sealed class LevelParameterWriter
{
    private static readonly ParameterValueConverter Converter = new();

    /// <summary>
    ///     Writes the target level's value into one element's parameter and reports the outcome.
    /// </summary>
    public ElementResult ApplyToTarget(
        Parameter parameter,
        Element element,
        LevelTarget target)
    {
        if (parameter.IsReadOnly)
        {
            target.Counters.ReadOnly++;
            return LevelFillResults.CreateResult(
                element,
                ElementStatus.ReadOnly,
                string.Empty,
                "Параметр только для чтения.");
        }

        return WriteToParameter(parameter, element, target);
    }

    /// <summary>
    ///     Writes the value into the resolved instance parameter and reports the write outcome.
    /// </summary>
    private static ElementResult WriteToParameter(
        Parameter parameter,
        Element element,
        LevelTarget target)
    {
        var elementId = element.Id.ToLong();
        var value = target.Assignment.Value;
        var outcome = TryWrite(parameter, value);
        target.Counters.Add(outcome);
        if (outcome == WriteOutcome.Failed)
        {
            if (target.FailedIds.Count < LevelFillResults.MaxLoggedIds) target.FailedIds.Add(elementId);
            return LevelFillResults.CreateResult(
                element,
                ElementStatus.Failed,
                string.Empty,
                "Значение не подходит под тип параметра или запись запрещена.");
        }

        return outcome switch
        {
            WriteOutcome.Applied => LevelFillResults.CreateResult(element, ElementStatus.Applied, WrittenText(parameter, value), string.Empty),
            WriteOutcome.Converted => LevelFillResults.CreateResult(element, ElementStatus.Converted, WrittenText(parameter, value), string.Empty),
            _ => LevelFillResults.CreateResult(element, ElementStatus.Unchanged, CurrentValue(parameter), string.Empty)
        };
    }

    /// <summary>
    ///     Converts the value to the parameter's storage type through
    ///     <see cref="ParameterValueConverter" /> and writes it. Text is copied as-is, integers are
    ///     parsed from plain numbers, and doubles are parsed unit-aware through the document's units:
    ///     «2100 мм» becomes 2100 millimetres in internal units, a bare number is interpreted in the
    ///     parameter's display unit. A write that goes through a conversion — a double from a text
    ///     carrying a unit suffix, or the <c>SetValueString</c> fallback Revit parses itself —
    ///     counts as converted, matching the status semantics of ParameterManager. The comparison
    ///     for "unchanged" is typed, not string-based.
    /// </summary>
    private static WriteOutcome TryWrite(Parameter parameter, string value)
    {
        try
        {
            var conversion = Converter.Convert(null, parameter, value);
            if (conversion.Kind == WriteKind.Fail) return WriteOutcome.Failed;

            if (conversion.Kind == WriteKind.SetValueString)
            {
                var text = conversion.Value as string;
                if (string.IsNullOrEmpty(text)) return WriteOutcome.Failed;
                if (parameter.HasValue
                    && string.Equals(parameter.AsString() ?? string.Empty, text, StringComparison.Ordinal))
                    return WriteOutcome.Unchanged;
                return parameter.SetValueString(text) ? WriteOutcome.Converted : WriteOutcome.Failed;
            }

            if (IsUnchanged(parameter, conversion.Value)) return WriteOutcome.Unchanged;
            if (!SetTyped(parameter, conversion.Value)) return WriteOutcome.Failed;

            return parameter.StorageType == StorageType.Double && HasUnitSuffix(value)
                ? WriteOutcome.Converted
                : WriteOutcome.Applied;
        }
        catch
        {
            return WriteOutcome.Failed;
        }
    }

    /// <summary>
    ///     The typed no-change check: strings compare ordinally, integers exactly, doubles within a
    ///     relative epsilon; an unset parameter never counts as unchanged.
    /// </summary>
    private static bool IsUnchanged(Parameter parameter, object? value)
    {
        switch (value)
        {
            case string text:
                return parameter.HasValue
                       && string.Equals(parameter.AsString() ?? string.Empty, text, StringComparison.Ordinal);
            case int integer:
                return parameter.HasValue && parameter.AsInteger() == integer;
            case double number:
                return parameter.HasValue && IsAlmostEqual(parameter.AsDouble(), number);
            default:
                return false;
        }
    }

    private static bool IsAlmostEqual(double left, double right)
    {
        var tolerance = 1e-9 * Math.Max(Math.Abs(left), Math.Abs(right));
        return Math.Abs(left - right) <= tolerance;
    }

    /// <summary>
    ///     A double write counts as converted when the text carried a unit suffix («2100 мм»); a bare
    ///     number is a plain write.
    /// </summary>
    private static bool HasUnitSuffix(string value) =>
        NumericTextParser.TryParseNumber(value, out _, out var suffix) && suffix.Length > 0;

    private static bool SetTyped(Parameter parameter, object? value)
    {
        switch (value)
        {
            case string text:
                return parameter.Set(text);
            case int integer:
                return parameter.Set(integer);
            case double number:
                return parameter.Set(number);
            default:
                return false;
        }
    }

    /// <summary>
    ///     The value shown in the results table for a write: the normalized input text for numeric
    ///     parameters («1 234,5» → «1234.5»), the raw text for string parameters.
    /// </summary>
    private static string WrittenText(Parameter parameter, string value) =>
        parameter.StorageType == StorageType.Double || parameter.StorageType == StorageType.Integer
            ? NumericTextParser.NormalizeDecimalSeparator(value)
            : value;

    /// <summary>
    ///     The parameter's current value after a no-op write: the stored text, the integer formatted
    ///     invariantly, or the double in its display units.
    /// </summary>
    private static string CurrentValue(Parameter parameter)
    {
        switch (parameter.StorageType)
        {
            case StorageType.String:
                return parameter.AsString() ?? string.Empty;
            case StorageType.Integer:
                return parameter.HasValue
                    ? parameter.AsInteger().ToString(CultureInfo.InvariantCulture)
                    : string.Empty;
            case StorageType.Double:
                return parameter.HasValue
                    ? parameter.AsValueString() ?? string.Empty
                    : string.Empty;
            default:
                return string.Empty;
        }
    }
}

internal enum WriteOutcome
{
    Applied,
    Converted,
    Unchanged,
    Failed
}
