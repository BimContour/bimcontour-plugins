using System;
using System.Globalization;
using Autodesk.Revit.DB;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Writes one form's name into an element's instance parameter, checking the parameter storage
///     type first; reports every outcome as an element result.
/// </summary>
internal sealed class SectionParameterWriter
{
    private static readonly ParameterValueConverter Converter = new();

    /// <summary>
    ///     Writes the form name into the resolved instance parameter and reports the write outcome.
    ///     <paramref name="note" /> is carried into the row's reason — it explains which form was
    ///     chosen when the element lies in several forms.
    /// </summary>
    public ElementResult ApplyToTarget(Parameter parameter, Element element, string formName, string note)
    {
        if (parameter.IsReadOnly)
            return SectionFillResults.CreateResult(
                element,
                ElementStatus.ReadOnly,
                string.Empty,
                SectionFillResults.ComposeReason(note, "Параметр только для чтения."));

        var outcome = TryWrite(parameter, formName);
        return outcome switch
        {
            WriteOutcome.Applied => SectionFillResults.CreateResult(element, ElementStatus.Applied, WrittenText(parameter, formName), note),
            WriteOutcome.Converted => SectionFillResults.CreateResult(element, ElementStatus.Converted, WrittenText(parameter, formName), note),
            WriteOutcome.Unchanged => SectionFillResults.CreateResult(element, ElementStatus.Unchanged, CurrentValue(parameter), note),
            _ => SectionFillResults.CreateResult(
                element,
                ElementStatus.Failed,
                string.Empty,
                SectionFillResults.ComposeReason(note, "Значение не подходит под тип параметра или запись запрещена."))
        };
    }

    /// <summary>
    ///     Converts the form name to the parameter's storage type through
    ///     <see cref="ParameterValueConverter" /> and writes it: a text name goes into a text
    ///     parameter as-is, a numeric name («2») into an integer parameter through the
    ///     <c>SetValueString</c> path, which counts as converted.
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
    ///     parameters, the raw text for string parameters.
    /// </summary>
    private static string WrittenText(Parameter parameter, string value) =>
        parameter.StorageType == StorageType.Double || parameter.StorageType == StorageType.Integer
            ? NumericTextParser.NormalizeDecimalSeparator(value)
            : value;

    /// <summary>
    ///     The parameter's current value after a no-op write.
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
