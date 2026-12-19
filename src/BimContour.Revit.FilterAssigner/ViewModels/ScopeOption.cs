using System.Collections.Generic;
using BimContour.Revit.FilterAssigner.Core.Definitions;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>A display label paired with an <see cref="AssignmentScope" />.</summary>
public sealed class ScopeOption
{
    public ScopeOption(string label, AssignmentScope value)
    {
        Label = label;
        Value = value;
    }

    /// <summary>The scopes offered by the assignment and settings tabs.</summary>
    public static IReadOnlyList<ScopeOption> All { get; } = new[]
    {
        new ScopeOption("Все в проекте", AssignmentScope.AllInProject),
        new ScopeOption("Активный вид", AssignmentScope.ActiveView)
    };

    public string Label { get; }

    public AssignmentScope Value { get; }
}
