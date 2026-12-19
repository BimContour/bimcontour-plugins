using System.Collections.Generic;
using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     The pre-run checks of the room type operations: the shared settings and one rule row each.
/// </summary>
internal static class RoomPurposeValidation
{
    /// <summary>
    ///     The target parameter and the door filter checks shared by the fill and the single-condition
    ///     assignment. The filter parameter name itself always has a value (an empty one falls back to
    ///     the default in <see cref="PurposeRuleSet" />), so only its mode and value are checked.
    /// </summary>
    public static string? ValidateSettings(PurposeRuleSet settings)
    {
        if (settings.TargetParameterName.Length == 0)
            return "Укажите параметр назначения на вкладке «Настройка».";

        if (settings.DoorFilterMode == DoorFilterMode.Equals && settings.DoorFilterValue.Length == 0)
            return "Укажите значение фильтра дверей для режима «Равно значению».";

        return null;
    }

    /// <summary>
    ///     The completeness check of one rule row: a hatch rule needs only its result, an element name
    ///     rule its markers and result, the room name rule its marker and result (the value and the
    ///     parameter are optional there), every other wall/room rule the parameter, value and result;
    ///     the room pair rule also its marker.
    /// </summary>
    public static string? ValidateRule(PurposeRule rule, int index)
    {
        if (rule.Source == RuleSource.Hatch)
        {
            if (rule.ResultValue.Length == 0)
                return $"Правило {index + 1} («Люк») не заполнено — укажите результат.";
            return null;
        }

        if (rule.Source == RuleSource.ElementName)
        {
            if (rule.NameMarker.Length == 0 || rule.ResultValue.Length == 0)
                return $"Правило {index + 1} («Имя элемента») не заполнено — заполните «Содержит» и результат.";
            return null;
        }

        // The room name source may check the name alone: the value and the parameter are optional there.
        if (rule.Source == RuleSource.RoomsNamed)
        {
            if (rule.NameMarker.Length == 0)
                return $"Правило {index + 1} («Помещения (имя)») не заполнено — укажите текст, который должен быть в имени помещения.";
            if (rule.ResultValue.Length == 0)
                return $"Правило {index + 1} («Помещения (имя)») не заполнено — укажите результат.";
            if (rule.ExpectedValue.Length > 0 && rule.ParameterName.Length == 0)
                return $"Правило {index + 1} («Помещения (имя)») не заполнено — для проверки значения укажите «Параметр».";
            return null;
        }

        if (rule.ParameterName.Length == 0 || rule.ExpectedValue.Length == 0 || rule.ResultValue.Length == 0)
            return $"Правило {index + 1} заполнено не полностью — заполните или удалите его.";

        if (rule.Source == RuleSource.RoomsPair && rule.NameMarker.Length == 0)
            return $"Правило {index + 1} («Помещения (разные)») не заполнено — укажите текст, который должно содержать значение второго помещения.";

        return null;
    }

    /// <summary>The first incomplete row message, or <see langword="null" /> when every row is complete.</summary>
    public static string? ValidateRules(IReadOnlyList<PurposeRule> rules)
    {
        for (var index = 0; index < rules.Count; index++)
        {
            var message = ValidateRule(rules[index], index);
            if (message is not null) return message;
        }

        return null;
    }
}
