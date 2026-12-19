using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     One collected element type: the descriptor the AI classifies and the instances its code covers.
///     The code is a type parameter, so the type is the unit of classification, of the table row and of
///     the write plan; the instances keep the element ids a type duplicate has to reassign.
/// </summary>
public sealed class ElementTypeSnapshot
{
    public ElementTypeSnapshot(ElementDescriptor descriptor, IReadOnlyList<long> instanceIds)
    {
        Descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        InstanceIds = instanceIds ?? throw new ArgumentNullException(nameof(instanceIds));
        if (instanceIds.Count == 0)
            throw new ArgumentException("A type covers at least one instance", nameof(instanceIds));
    }

    /// <summary>The descriptor of the type: the first collected instance, with its spatial context.</summary>
    public ElementDescriptor Descriptor { get; }

    /// <summary>The ids of the type's instances, in collector order.</summary>
    public IReadOnlyList<long> InstanceIds { get; }

    /// <summary>How many instances the type's code covers.</summary>
    public int InstanceCount => InstanceIds.Count;
}
