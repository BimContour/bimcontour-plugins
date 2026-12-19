using System;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     A stored template: a kind discriminator together with its definition. The name lives on the definition.
/// </summary>
public sealed class ModelTemplate
{
    /// <summary>
    ///     Creates the template. Fails fast on a missing definition.
    /// </summary>
    public ModelTemplate(TemplateDefinition definition)
    {
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        Kind = definition is ScheduleDefinition ? TemplateKind.Schedule : TemplateKind.View;
    }

    public TemplateKind Kind { get; }

    public TemplateDefinition Definition { get; }

    public string Name => Definition.Name;
}
