using System;

namespace BimContour.Revit.LevelParameter.Models;

/// <summary>
///     A view template offered by the «Планы»/«3D» tabs: its element id as a plain value (the tabs
///     persist it; null is the «Без шаблона» choice) and its name for the combo box.
/// </summary>
public sealed class ViewTemplateOption
{
    public ViewTemplateOption(long? id, string name)
    {
        Id = id;
        Name = name ?? throw new ArgumentNullException(nameof(name));
    }

    /// <summary>The combo entry of a tab where the template is optional: no template, only the isolation filter.</summary>
    public static ViewTemplateOption None { get; } = new(null, "Без шаблона");

    public long? Id { get; }

    public string Name { get; }
}
