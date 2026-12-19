using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>
///     Formats a position's classification rule for the model view: the condition tree with
///     «И»/«ИЛИ» and parentheses, or the flat property list when the export has no tree.
/// </summary>
public static class ClassificationRuleText
{
    /// <summary>
    ///     Formats the rule of a classification. An empty rule is shown as an explicit warning text
    ///     instead of an empty cell.
    /// </summary>
    public static string Format(PositionClassification classification)
    {
        if (classification is null) throw new ArgumentNullException(nameof(classification));
        if (classification.IsEmptyRule) return "Пустое правило — статья не сопоставляется";

        if (classification.Conditions is not null && classification.Conditions.HasLeaves)
            return FormatNode(classification.Conditions);

        if (classification.Properties.Count > 0)
            return string.Join(" И ", classification.Properties.Select(condition => condition.DisplayText));

        return "Правило не задано";
    }

    /// <summary>Formats one condition-tree node.</summary>
    public static string FormatNode(ConditionNode node)
    {
        if (node is null) throw new ArgumentNullException(nameof(node));

        if (node.Kind == ConditionNodeKind.Leaf)
            return node.Condition?.DisplayText ?? "?";

        if (node.Children.Count == 0) return node.Kind == ConditionNodeKind.And ? "И (пусто)" : "ИЛИ (пусто)";

        var separator = node.Kind == ConditionNodeKind.And ? " И " : " ИЛИ ";
        var text = new StringBuilder();
        for (var index = 0; index < node.Children.Count; index++)
        {
            if (index > 0) text.Append(separator);
            text.Append(FormatNode(node.Children[index]));
        }

        return node.Kind == ConditionNodeKind.And ? text.ToString() : "(" + text + ")";
    }

    /// <summary>
    ///     Formats a list of parameter names for a table cell, e.g. «Demo_Описание · Площадь».
    /// </summary>
    public static string FormatNames(IReadOnlyList<string> names, string emptyText = "—")
    {
        if (names is null) throw new ArgumentNullException(nameof(names));
        return names.Count == 0 ? emptyText : string.Join(" · ", names);
    }
}
