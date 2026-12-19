using System;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Writes one constant value into one element's parameter and reports the outcome as a result
///     row. Resolution, read-only checks, conversion and the typed no-change check all happen before
///     the write, so a failure never leaves a half-converted value behind.
/// </summary>
public sealed class ConstantValueWriter
{
    private static readonly ParameterValueConverter Converter = new();

    private readonly FilterCatalogService _catalog;

    public ConstantValueWriter(FilterCatalogService catalog)
    {
        _catalog = catalog;
    }

    /// <summary>
    ///     Applies the constant to the element instance or its type. <paramref name="overwriteExisting" />
    ///     false leaves a parameter that already has a value untouched.
    /// </summary>
    public AssignmentResultRow Apply(
        Element element,
        string parameterName,
        string constantValue,
        TargetKind kind,
        bool overwriteExisting)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));

        var parameter = _catalog.ResolveParameter(element.Document, element, parameterName, kind);
        if (parameter is null)
        {
            // Distinguish a parameter that exists only on the type: the user picked the instance
            // kind, and the fix is choosing «Тип» rather than looking for a missing parameter.
            var reason = kind == TargetKind.Instance && element.FindParameter(parameterName) is not null
                ? "Параметр есть только у типа — выберите вид «Тип»."
                : $"Нет параметра «{parameterName}».";
            return Row(element, parameterName, AssignmentStatus.MissingParameter, reason);
        }

        if (parameter.IsReadOnly)
            return Row(element, parameterName, AssignmentStatus.ReadOnly, "Параметр только для чтения.");

        if (!overwriteExisting && HasExistingValue(parameter))
            return Row(element, parameterName, AssignmentStatus.Unchanged);

        var conversion = Converter.ConvertConstant(constantValue, parameter);
        if (conversion.Kind == WriteKind.Fail)
            return Row(element, parameterName, AssignmentStatus.Failed, conversion.Reason);

        // The typed no-change check runs before the write: equality is judged on the stored value,
        // not on the user text, so «2100 мм» equal to a stored 2100 mm counts as unchanged.
        if (IsSameValue(parameter, conversion.Value))
            return Row(element, parameterName, AssignmentStatus.Unchanged);

        try
        {
            if (!WriteValue(parameter, conversion))
                return Row(
                    element,
                    parameterName,
                    AssignmentStatus.Failed,
                    conversion.Reason ?? "Значение не подходит под тип параметра или запись запрещена.");
        }
        catch (Exception exception)
        {
            return Row(element, parameterName, AssignmentStatus.Failed, exception.Message);
        }

        var status = IsConverted(parameter, constantValue, conversion)
            ? AssignmentStatus.Converted
            : AssignmentStatus.Applied;
        return Row(element, parameterName, status);
    }

    /// <summary>
    ///     An empty text is not an existing value: <c>Set(string.Empty)</c> still reports
    ///     <c>HasValue</c>, but the field is blank and must be fillable with overwrite disabled.
    /// </summary>
    private static bool HasExistingValue(Parameter parameter)
    {
        if (parameter.StorageType == StorageType.String)
            return !string.IsNullOrEmpty(parameter.AsString());

        return parameter.HasValue;
    }

    /// <summary>
    ///     A write counts as converted when Revit parses the normalized text itself, or when a
    ///     numeric constant carried a unit suffix that was converted into internal units.
    /// </summary>
    private static bool IsConverted(Parameter parameter, string constantValue, ConversionResult conversion)
    {
        if (conversion.Kind == WriteKind.SetValueString) return true;
        if (parameter.StorageType != StorageType.Double) return false;

        return NumericTextParser.TryParseNumber(constantValue, out _, out var unitSuffix)
               && unitSuffix.Length > 0;
    }

    /// <summary>
    ///     The typed no-change check: strings compare ordinally, integers and ids exactly, doubles
    ///     within a relative epsilon; an unset parameter never counts as equal.
    /// </summary>
    private static bool IsSameValue(Parameter parameter, object? value)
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
            case ElementId id:
                return parameter.HasValue && parameter.AsElementId() == id;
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
    ///     Applies the conversion result: a typed <c>Set</c>, or <c>SetValueString</c> with the
    ///     normalized text.
    /// </summary>
    private static bool WriteValue(Parameter parameter, ConversionResult conversion)
    {
        switch (conversion.Kind)
        {
            case WriteKind.TypedValue:
                return conversion.Value switch
                {
                    string text => parameter.Set(text),
                    int integer => parameter.Set(integer),
                    double number => parameter.Set(number),
                    ElementId id => parameter.Set(id),
                    _ => false
                };
            case WriteKind.SetValueString:
                return conversion.Value is string normalizedText && parameter.SetValueString(normalizedText);
            default:
                return false;
        }
    }

    private static AssignmentResultRow Row(
        Element element,
        string parameterName,
        AssignmentStatus status,
        string? reason = null)
    {
        return new AssignmentResultRow(
            element.Id.ToLong(),
            element.Category?.Name ?? string.Empty,
            element.Name,
            parameterName,
            status,
            reason);
    }
}
