using System;
using System.Globalization;
using Autodesk.Revit.DB;
using BimContour.Revit.RoomPurpose.Core.Definitions;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     Writes the resolved value into an element's instance parameter, checking the parameter storage
///     type first; reports every outcome as an element result.
/// </summary>
internal sealed class RoomPurposeWriter
{
    private static readonly ParameterValueConverter Converter = new();

    private enum WriteOutcome
    {
        Applied,
        Unchanged,
        Failed
    }

    /// <summary>
    ///     Writes the resolved value into the element's instance parameter and reports the write
    ///     outcome.
    /// </summary>
    public ElementResult ApplyToTarget(Parameter parameter, FamilyInstance element, string value, string source)
    {
        if (parameter.IsReadOnly)
            return RoomFillResults.CreateResult(element, ElementStatus.ReadOnly, string.Empty, source, "Параметр только для чтения.");

        var outcome = TryWrite(parameter, value);
        return outcome switch
        {
            WriteOutcome.Applied => RoomFillResults.CreateResult(element, ElementStatus.Applied, WrittenText(parameter, value), source, string.Empty),
            WriteOutcome.Unchanged => RoomFillResults.CreateResult(element, ElementStatus.Unchanged, CurrentValue(parameter), source, string.Empty),
            _ => RoomFillResults.CreateResult(element, ElementStatus.Failed, string.Empty, source, "Значение не подходит под тип параметра или запись запрещена.")
        };
    }

    /// <summary>
    ///     Converts the value to the parameter's storage type through
    ///     <see cref="ParameterValueConverter" /> and writes it: a text value goes into a text
    ///     parameter as-is, a numeric value («2») into an integer parameter through the
    ///     <c>SetValueString</c> path.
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
                return parameter.SetValueString(text) ? WriteOutcome.Applied : WriteOutcome.Failed;
            }

            if (IsUnchanged(parameter, conversion.Value)) return WriteOutcome.Unchanged;
            if (!SetTyped(parameter, conversion.Value)) return WriteOutcome.Failed;

            return WriteOutcome.Applied;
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
