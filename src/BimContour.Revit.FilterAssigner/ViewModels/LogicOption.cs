using System.Collections.Generic;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>A display label paired with the filter's <see cref="ElementFilterLogic" />.</summary>
public sealed class LogicOption
{
    public LogicOption(string label, ElementFilterLogic value)
    {
        Label = label;
        Value = value;
    }

    /// <summary>The logic choices offered by the filter builder.</summary>
    public static IReadOnlyList<LogicOption> All { get; } = new[]
    {
        new LogicOption("Все условия (И)", ElementFilterLogic.And),
        new LogicOption("Любое условие (ИЛИ)", ElementFilterLogic.Or)
    };

    public string Label { get; }

    public ElementFilterLogic Value { get; }
}
