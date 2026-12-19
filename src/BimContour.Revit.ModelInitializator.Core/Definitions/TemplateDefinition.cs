using System;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     Common part of a stored template. Concrete kinds are <see cref="ScheduleDefinition" />
///     and <see cref="ViewDefinition" />.
/// </summary>
public abstract class TemplateDefinition
{
    /// <summary>
    ///     Creates the definition. Fails fast on an empty name.
    /// </summary>
    protected TemplateDefinition(string name)
    {
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Template name is required", nameof(name))
            : name;
    }

    public string Name { get; }
}
