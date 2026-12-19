using Autodesk.Revit.DB;
using BimContour.Revit.Ui.Core.Conversion;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Parses a filter rule's numeric value with the same unit semantics as
///     <c>ParameterValueConverter</c>: the document's units parse a value carrying a unit suffix,
///     a bare number is read in the parameter's display unit, and a suffix the document cannot parse
///     is an error rather than a silently dropped unit.
/// </summary>
internal static class RuleValueParser
{
    public enum Outcome
    {
        /// <summary>The value was parsed into Revit internal units.</summary>
        Parsed,

        /// <summary>The text does not start with a number.</summary>
        NotNumber,

        /// <summary>The text carries a unit suffix the document's units do not recognize.</summary>
        UnknownUnit
    }

    public static Outcome TryParseInternal(
        Document document,
        ForgeTypeId? dataType,
        ForgeTypeId? unitTypeId,
        string text,
        out double value,
        out string unitSuffix)
    {
        value = 0.0;
        unitSuffix = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return Outcome.NotNumber;

        // A number with a unit suffix («2.1 m», «2100 мм»): the document's units convert it.
        if (TryParseWithDocumentUnits(document, dataType, text, out value)) return Outcome.Parsed;

        if (!NumericTextParser.TryParseNumber(text, out var number, out unitSuffix))
            return Outcome.NotNumber;

        // Without a measurable data type the units cannot be judged: Revit 2022 returns a null data
        // type for many parameters, and Number/percentage parameters are not measurable. The leading
        // number is then read in the parameter's unit; validating the suffix would reject valid text.
        if (!IsMeasurable(dataType))
        {
            value = ConvertBareNumber(number, unitTypeId);
            return Outcome.Parsed;
        }

        // The suffix survived the document's parser: the unit is unknown, not a bare number.
        if (unitSuffix.Length > 0) return Outcome.UnknownUnit;

        value = ConvertBareNumber(number, unitTypeId);
        return Outcome.Parsed;
    }

    public static Outcome TryParseInternal(
        Document document,
        Parameter parameter,
        string text,
        out double value,
        out string unitSuffix)
    {
        var dataType = parameter.Definition?.GetDataType();
        var unitTypeId = parameter.StorageType == StorageType.Double ? parameter.GetUnitTypeId() : null;
        return TryParseInternal(document, dataType, unitTypeId, text, out value, out unitSuffix);
    }

    private static bool TryParseWithDocumentUnits(
        Document document,
        ForgeTypeId? dataType,
        string text,
        out double value)
    {
        value = 0.0;
        if (dataType is null || string.IsNullOrEmpty(dataType.TypeId)) return false;

        try
        {
            return IsMeasurable(dataType)
                   && UnitFormatUtils.TryParse(document.GetUnits(), dataType, text, out value);
        }
        catch
        {
            // A non-measurable spec has no units to parse.
            return false;
        }
    }

    private static bool IsMeasurable(ForgeTypeId? dataType)
    {
        if (dataType is null || string.IsNullOrEmpty(dataType.TypeId)) return false;

        try
        {
            return UnitUtils.IsMeasurableSpec(dataType);
        }
        catch
        {
            return false;
        }
    }

    private static double ConvertBareNumber(double number, ForgeTypeId? unitTypeId)
    {
        if (unitTypeId is null || string.IsNullOrEmpty(unitTypeId.TypeId)) return number;

        return UnitUtils.ConvertToInternalUnits(number, unitTypeId);
    }
}
