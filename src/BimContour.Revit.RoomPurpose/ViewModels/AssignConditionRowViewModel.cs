using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     One read-only condition of the «Назначение» tab: the rule copied from the «Настройка» table, its
///     readable description and the value it assigns.
/// </summary>
public sealed class AssignConditionRowViewModel
{
    public AssignConditionRowViewModel(PurposeRule rule, string condition)
    {
        Rule = rule;
        Condition = condition;
        Value = rule.ResultValue;
    }

    /// <summary>The rule copied from the «Настройка» table; the assignment run writes its value.</summary>
    public PurposeRule Rule { get; }

    /// <summary>The readable condition description, e.g. «Помещения: «Demo_Назначение» = «Служебные помещения» (хотя бы одно)».</summary>
    public string Condition { get; }

    /// <summary>The room type value the condition assigns.</summary>
    public string Value { get; }
}
