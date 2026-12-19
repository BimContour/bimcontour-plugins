using System;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     One element type of the model that already carries a classifier code: the evidence the generated
///     model context file cites as an example of the document's current parameterization. The Revit
///     layer fills it from the AI snapshot, so the descriptor is the very data the assignment prompt
///     sends for that type — category, family, type name, materials, dimensions and spatial context.
/// </summary>
public sealed class ModelContextSample
{
    public ModelContextSample(ElementDescriptor descriptor, int instanceCount, string? codeDescription = null)
    {
        Descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        InstanceCount = instanceCount < 1 ? 1 : instanceCount;

        var description = codeDescription?.Trim();
        CodeDescription = string.IsNullOrEmpty(description) ? null : description;
    }

    /// <summary>The type's descriptor: the fields the examples section is built from.</summary>
    public ElementDescriptor Descriptor { get; }

    /// <summary>
    ///     The code's description read from the model itself (the type's «Описание по классификатору»
    ///     parameter, computed by the connected classification table), or <see langword="null" /> when
    ///     the model has none. It names the code section even when the working set does not contain the
    ///     position, so a generated rule is never left without a title.
    /// </summary>
    public string? CodeDescription { get; }

    /// <summary>
    ///     How many instances the type's code covers. A type always covers at least one instance, so a
    ///     value below one is read as one.
    /// </summary>
    public int InstanceCount { get; }
}
