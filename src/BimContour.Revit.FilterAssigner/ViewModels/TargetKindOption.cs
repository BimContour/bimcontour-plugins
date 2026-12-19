using System.Collections.Generic;
using BimContour.Revit.FilterAssigner.Core.Definitions;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>A display label paired with a <see cref="TargetKind" />.</summary>
public sealed class TargetKindOption
{
    public TargetKindOption(string label, TargetKind value)
    {
        Label = label;
        Value = value;
    }

    /// <summary>The assignment targets offered by the assignment rule builder.</summary>
    public static IReadOnlyList<TargetKindOption> All { get; } = new[]
    {
        new TargetKindOption("Экземпляр", TargetKind.Instance),
        new TargetKindOption("Тип", TargetKind.Type)
    };

    public string Label { get; }

    public TargetKind Value { get; }
}
