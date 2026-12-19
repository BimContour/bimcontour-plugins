using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Core.Filtering;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Compiles single filter rules into native Revit filters where the API allows it. Rules that
///     cannot be compiled (pseudo parameters other than <c>ID</c>/<c>TypeID</c>, the presence check
///     «Параметр существует», text operators on numeric storage, unparsable values, OR sets) are
///     reported as client-side rules.
/// </summary>
internal sealed class ElementFilterRuleCompiler
{
    /// <summary>
    ///     Compiles one rule. <see cref="RuleCompilation.Unresolved" /> means the rule cannot be
    ///     trusted: its parameter exists nowhere in the document, or a numeric value carries a unit
    ///     the document cannot parse. The caller must return an empty set plus <paramref name="warning" />
    ///     instead of silently dropping the rule.
    /// </summary>
    public RuleCompilation Compile(
        Document document,
        RulePlan plan,
        ElementFilterLogic logic,
        Dictionary<string, FilterParameterInfo?> parameterCache,
        out ElementFilter? nativeFilter,
        out string? warning)
    {
        nativeFilter = null;
        warning = null;

        var rule = plan.Rule;

        // «Параметр существует» asks for presence, not for a matching value: an empty value counts
        // too, while Revit's native has-value filter asks for a non-empty value. The rule is
        // therefore always evaluated client-side; a real parameter that exists nowhere in the
        // document still aborts the run with a warning instead of silently selecting nothing.
        if (rule.Operator == ParameterRuleOperator.Exists)
        {
            if (plan.IsPseudo) return RuleCompilation.Client;

            if (GetParameterInfo(document, rule.ParameterName, parameterCache) is null)
            {
                warning = $"Параметр «{rule.ParameterName}» не найден в документе.";
                return RuleCompilation.Unresolved;
            }

            return RuleCompilation.Client;
        }

        if (plan.IsPseudo)
        {
            var canonicalName = PseudoParameterEvaluator.ResolveCanonicalName(plan.Rule.ParameterName);
            if (canonicalName is PseudoParameter.BottomZ or PseudoParameter.TopZ
                && !PseudoParameterEvaluator.IsElevationUnitAccepted(plan.Rule.Value, out var elevationSuffix))
            {
                warning = $"Не распознана единица «{elevationSuffix}» в значении правила «{plan.Rule.ParameterName}».";
                return RuleCompilation.Unresolved;
            }

            if (logic == ElementFilterLogic.Or) return RuleCompilation.Client;

            nativeFilter = CompilePseudoIdRule(plan.Rule);
            return nativeFilter is null ? RuleCompilation.Client : RuleCompilation.Native;
        }

        var parameter = GetParameterInfo(document, rule.ParameterName, parameterCache);
        if (parameter is null)
        {
            warning = $"Параметр «{rule.ParameterName}» не найден в документе.";
            return RuleCompilation.Unresolved;
        }

        // A numeric value with a unit suffix is parsed once, with the document's units. A suffix the
        // document does not recognize aborts the run: reading «2100 попугаев» as 2100 would write or
        // select the wrong elements.
        double? numericValue = null;
        if (parameter.StorageType == StorageType.Double && plan.SupportsNumericComparison)
        {
            var outcome = RuleValueParser.TryParseInternal(
                document, parameter.DataType, parameter.UnitTypeId, rule.Value, out var value, out var suffix);
            if (outcome == RuleValueParser.Outcome.UnknownUnit)
            {
                warning = $"Не распознана единица «{suffix}» в значении правила «{rule.Value}».";
                return RuleCompilation.Unresolved;
            }

            if (outcome == RuleValueParser.Outcome.Parsed) numericValue = value;
        }

        // The ordering operators compare numbers, so their rule value has to be one. A text parameter
        // may legitimately hold numbers (a storey number such as «-3» or «10»), so it is not rejected
        // by storage type; a value that does not start with a number can never match, and aborting
        // beats a silently empty assignment.
        if (plan.OperatorGroup == RuleOperatorGroup.Numeric &&
            !NumericTextParser.TryParseNumber(rule.Value, out _, out _))
        {
            warning = $"Значение «{rule.Value}» правила «{rule.ParameterName}» не является числом: " +
                      "операторы «Больше»/«Меньше» сравнивают только числа.";
            return RuleCompilation.Unresolved;
        }

        // OR evaluates categories and every rule client-side: native filters only narrow an AND set.
        if (logic == ElementFilterLogic.Or) return RuleCompilation.Client;

        nativeFilter = parameter.StorageType switch
        {
            StorageType.Double when numericValue is { } number => CompileDoubleRule(parameter, rule, number),
            StorageType.Integer when plan.SupportsNumericComparison => CompileIntegerRule(parameter, rule),
            StorageType.String => CompileStringRule(parameter, rule),
            _ => null
        };
        return nativeFilter is null ? RuleCompilation.Client : RuleCompilation.Native;
    }

    private static ElementFilter? CompileStringRule(FilterParameterInfo parameter, ParameterEqualityRule rule)
    {
        FilterStringRuleEvaluator evaluator;
        bool inverted;
        switch (rule.Operator)
        {
            case ParameterRuleOperator.Equals:
                evaluator = new FilterStringEquals();
                inverted = false;
                break;
            case ParameterRuleOperator.NotEquals:
                evaluator = new FilterStringEquals();
                inverted = true;
                break;
            case ParameterRuleOperator.Contains:
                evaluator = new FilterStringContains();
                inverted = false;
                break;
            case ParameterRuleOperator.NotContains:
                evaluator = new FilterStringContains();
                inverted = true;
                break;
            default:
                return null;
        }

        var provider = new ParameterValueProvider(parameter.Id);
        return new ElementParameterFilter(new FilterStringRule(provider, evaluator, rule.Value), inverted);
    }

    private static ElementFilter? CompileDoubleRule(
        FilterParameterInfo parameter,
        ParameterEqualityRule rule,
        double value)
    {
        var evaluator = NumericEvaluator(rule.Operator);
        if (evaluator is null) return null;

        // Revit requires a positive epsilon.
        var tolerance = rule.Tolerance > 0 ? rule.Tolerance : ParameterEqualityRule.DefaultTolerance;
        var provider = new ParameterValueProvider(parameter.Id);
        var inverted = rule.Operator == ParameterRuleOperator.NotEquals;
        return new ElementParameterFilter(
            new FilterDoubleRule(provider, evaluator, value, tolerance),
            inverted);
    }

    private static ElementFilter? CompileIntegerRule(FilterParameterInfo parameter, ParameterEqualityRule rule)
    {
        var evaluator = NumericEvaluator(rule.Operator);
        if (evaluator is null) return null;
        if (!NumericTextParser.TryParseInteger(rule.Value, out var value)) return null;

        var provider = new ParameterValueProvider(parameter.Id);
        var inverted = rule.Operator == ParameterRuleOperator.NotEquals;
        return new ElementParameterFilter(new FilterIntegerRule(provider, evaluator, value), inverted);
    }

    /// <summary>
    ///     Compiles an id pseudo rule (<c>ID</c>/<c>TypeID</c>) into a native element id filter. The
    ///     built-in parameter compares the element itself for <c>ID</c> and its type for
    ///     <c>TypeID</c>.
    /// </summary>
    private static ElementFilter? CompilePseudoIdRule(ParameterEqualityRule rule)
    {
        var canonicalName = PseudoParameterEvaluator.ResolveCanonicalName(rule.ParameterName);
        if (canonicalName is not (PseudoParameter.Id or PseudoParameter.TypeId)) return null;
        if (rule.Operator is not (ParameterRuleOperator.Equals or ParameterRuleOperator.NotEquals)) return null;
        if (!TryParseElementId(rule.Value, out var id)) return null;

        var builtInParameter = canonicalName == PseudoParameter.Id
            ? BuiltInParameter.ID_PARAM
            : BuiltInParameter.SYMBOL_ID_PARAM;
        var provider = new ParameterValueProvider(new ElementId(builtInParameter));
        var filterRule = new FilterElementIdRule(provider, new FilterNumericEquals(), id);
        return new ElementParameterFilter(filterRule, rule.Operator == ParameterRuleOperator.NotEquals);
    }

    private static FilterNumericRuleEvaluator? NumericEvaluator(ParameterRuleOperator @operator) => @operator switch
    {
        ParameterRuleOperator.Equals => new FilterNumericEquals(),
        ParameterRuleOperator.NotEquals => new FilterNumericEquals(),
        ParameterRuleOperator.Greater => new FilterNumericGreater(),
        ParameterRuleOperator.Less => new FilterNumericLess(),
        ParameterRuleOperator.GreaterOrEqual => new FilterNumericGreaterOrEqual(),
        ParameterRuleOperator.LessOrEqual => new FilterNumericLessOrEqual(),
        _ => null
    };

    /// <summary>
    ///     Resolves a parameter display name to the <see cref="ElementId" /> a
    ///     <see cref="ParameterValueProvider" /> needs. The element scan reads the parameter from the
    ///     first element that carries it (including its type); a shared-parameter definition is the
    ///     fallback, but it carries no storage type, so such rules stay client-side.
    /// </summary>
    private static FilterParameterInfo? GetParameterInfo(
        Document document,
        string name,
        Dictionary<string, FilterParameterInfo?> cache)
    {
        if (cache.TryGetValue(name, out var cached)) return cached;

        FilterParameterInfo? info = null;
        foreach (var element in document.CollectElements().Instances().ToElements())
        {
            var parameter = element.FindParameter(name);
            if (parameter is null) continue;

            var unitTypeId = parameter.StorageType == StorageType.Double ? parameter.GetUnitTypeId() : null;
            var dataType = parameter.Definition?.GetDataType();
            info = new FilterParameterInfo(parameter.Id, parameter.StorageType, unitTypeId, dataType);
            break;
        }

        if (info is null)
        {
            var shared = document.CollectElements()
                .OfClass<SharedParameterElement>()
                .ToElements()
                .FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));

            if (shared is not null) info = new FilterParameterInfo(shared.Id, null, null, null);
        }

        cache[name] = info;
        return info;
    }

    private static bool TryParseElementId(string text, out ElementId id)
    {
        id = ElementId.InvalidElementId;
        var normalized = NumericTextParser.NormalizeDecimalSeparator(text).Trim();
        if (!long.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            return false;

#if !REVIT2024_OR_GREATER
        if (value < int.MinValue || value > int.MaxValue) return false;
#endif

        id = CreateElementId(value);
        return true;
    }

    private static ElementId CreateElementId(long value)
    {
#if REVIT2024_OR_GREATER
        return new ElementId(value);
#else
        return new ElementId((int)value);
#endif
    }
}

/// <summary>How a filter rule was handled.</summary>
internal enum RuleCompilation
{
    Native,

    Client,

    /// <summary>The rule cannot be trusted; the run aborts with a warning.</summary>
    Unresolved
}
