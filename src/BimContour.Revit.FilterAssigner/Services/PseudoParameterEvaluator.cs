using System;
using System.Globalization;
using Autodesk.Revit.DB;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Computes pseudo-parameter values (id, type id, group, geometry bounds, MEP context, name and
///     category) and compares them with filter rules. Pseudo parameters have no
///     <c>BuiltInParameter</c>, so these rules can only be evaluated client-side.
/// </summary>
internal sealed class PseudoParameterEvaluator
{
    /// <summary>Matches one element against a pseudo-parameter rule.</summary>
    public bool Matches(Element element, ParameterEqualityRule rule)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (rule is null) throw new ArgumentNullException(nameof(rule));

        var actual = TryGetValue(element, rule.ParameterName);

        // «Параметр существует» only asks whether the pseudo value is available; it compares nothing.
        if (rule.Operator == ParameterRuleOperator.Exists) return actual is not null;

        if (actual is null)
            return rule.Operator is ParameterRuleOperator.NotEquals or ParameterRuleOperator.NotContains;

        var canonicalName = ResolveCanonicalName(rule.ParameterName);
        if (IsBooleanParameter(canonicalName)) return MatchesBoolean(actual, rule);
        if (IsElevationParameter(canonicalName)) return MatchesElevation(actual, rule);

        return RuleValueComparer.Matches(actual, rule);
    }

    /// <summary>
    ///     Reads the value of a pseudo parameter in a portable text form: ids and elevations as
    ///     invariant numbers, booleans as «Да»/«Нет». Returns <see langword="null" /> when the
    ///     element has no such value (for example, a detached element has no group).
    /// </summary>
    public string? TryGetValue(Element element, string pseudoName)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));

        var canonicalName = ResolveCanonicalName(pseudoName);
        switch (canonicalName)
        {
            case PseudoParameter.Id:
                return IdText(element.Id);
            case PseudoParameter.TypeId:
                var typeId = element.GetTypeId();
                return typeId is null || typeId == ElementId.InvalidElementId ? null : IdText(typeId);
            case PseudoParameter.Group:
                return GroupName(element);
            case PseudoParameter.Curtain:
                return BooleanText(element is Wall wall && wall.CurtainGrid is not null);
            case PseudoParameter.Nested:
                return BooleanText(element is FamilyInstance instance && instance.SuperComponent is not null);
            case PseudoParameter.InMepSystem:
                return BooleanText(IsInMepSystem(element));
            case PseudoParameter.BottomZ:
                return ElevationText(element, top: false);
            case PseudoParameter.TopZ:
                return ElevationText(element, top: true);
            case PseudoParameter.Name:
                return element.Name;
            case PseudoParameter.Category:
                return element.Category?.Name;
            default:
                return null;
        }
    }

    /// <summary>
    ///     Maps a canonical English pseudo name or any of its aliases (including Russian) to the
    ///     canonical name; <see langword="null" /> when the name is not a pseudo parameter.
    /// </summary>
    /// <summary>
    ///     Elevations are entered in millimetres: no suffix and «мм»/«mm» are accepted. Any other
    ///     suffix cannot be interpreted (the value is compared in millimetres), so the rule must be
    ///     rejected instead of silently reading it as millimetres. Non-numeric text is left to the
    ///     normal comparison, which yields no match.
    /// </summary>
    internal static bool IsElevationUnitAccepted(string text, out string unitSuffix)
    {
        unitSuffix = string.Empty;
        if (!NumericTextParser.TryParseNumber(text, out _, out unitSuffix)) return true;

        return unitSuffix.Length == 0
               || string.Equals(unitSuffix, "мм", StringComparison.OrdinalIgnoreCase)
               || string.Equals(unitSuffix, "mm", StringComparison.OrdinalIgnoreCase);
    }

    internal static string? ResolveCanonicalName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;

        foreach (var parameter in PseudoParameter.Catalog)
        {
            if (parameter.Matches(name, StringComparison.OrdinalIgnoreCase))
                return parameter.CanonicalName;
        }

        return null;
    }

    private static bool IsBooleanParameter(string? canonicalName) => canonicalName is
        PseudoParameter.Curtain or PseudoParameter.Nested or PseudoParameter.InMepSystem;

    private static bool IsElevationParameter(string? canonicalName) => canonicalName is
        PseudoParameter.BottomZ or PseudoParameter.TopZ;

    private static bool MatchesBoolean(string actual, ParameterEqualityRule rule)
    {
        if (!RuleValueComparer.TryParseBoolean(actual, out var actualValue) ||
            !RuleValueComparer.TryParseBoolean(rule.Value, out var expectedValue))
            return RuleValueComparer.Matches(actual, rule);

        return rule.Operator switch
        {
            ParameterRuleOperator.Equals => actualValue == expectedValue,
            ParameterRuleOperator.NotEquals => actualValue != expectedValue,
            _ => RuleValueComparer.Matches(actual, rule)
        };
    }

    /// <summary>
    ///     Compares an elevation: the element value is stored in internal feet relative to the
    ///     project base point, the rule value is entered in millimetres. v1 reads the bounding box;
    ///     exact geometry tessellation is a later iteration.
    /// </summary>
    private static bool MatchesElevation(string actualText, ParameterEqualityRule rule)
    {
        if (!NumericTextParser.TryParseNumber(actualText, out var actual, out _) ||
            !NumericTextParser.TryParseNumber(rule.Value, out var millimetres, out _))
            return false;

        var expected = UnitUtils.ConvertToInternalUnits(millimetres, UnitTypeId.Millimeters);
        return RuleValueComparer.MatchesNumeric(actual, expected, rule);
    }

    private static string? GroupName(Element element)
    {
        var groupId = element.GroupId;
        if (groupId is null || groupId == ElementId.InvalidElementId) return null;

        return groupId.ToElement<Element>(element.Document)?.Name;
    }

    private static bool IsInMepSystem(Element element)
    {
        try
        {
            if (element is MEPCurve curve) return curve.MEPSystem is not null;
            if (element is FamilyInstance instance) return instance.MEPModel is not null;
            return false;
        }
        catch
        {
            // MEPModel throws for families that carry no MEP model.
            return false;
        }
    }

    private static string? ElevationText(Element element, bool top)
    {
        var boundingBox = element.get_BoundingBox(null);
        if (boundingBox is null) return null;

        var basePointZ = BasePoint.GetProjectBasePoint(element.Document).Position.Z;
        var z = top ? boundingBox.Max.Z : boundingBox.Min.Z;
        return (z - basePointZ).ToString("R", CultureInfo.InvariantCulture);
    }

    private static string IdText(ElementId id)
    {
#if REVIT2024_OR_GREATER
        return id.Value.ToString(CultureInfo.InvariantCulture);
#else
        return id.IntegerValue.ToString(CultureInfo.InvariantCulture);
#endif
    }

    private static string BooleanText(bool value) => value ? "Да" : "Нет";
}
