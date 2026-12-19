using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     One element type the collection excluded from the AI classification automatically, by the
///     rules a model element cannot be parameterized by: an opening, a railing support, a finishing
///     built-up, an element without geometry or location, or a type that already carries the stub
///     code «999». The type is not shown in the «Выбор» table; the collection writes the stub into it
///     in one transaction, exactly like the categories the user excluded.
/// </summary>
public sealed class ExcludedTypeSnapshot
{
    private readonly List<long> _instanceIds;

    public ExcludedTypeSnapshot(
        ElementDescriptor descriptor,
        ElementExclusionReason reason,
        IReadOnlyList<long> instanceIds)
    {
        Descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        Reason = reason;
        _instanceIds = instanceIds?.ToList() ?? throw new ArgumentNullException(nameof(instanceIds));
    }

    /// <summary>The descriptor of the type's representative instance: the row identity and the codes.</summary>
    public ElementDescriptor Descriptor { get; }

    /// <summary>Why the type is not classified; <see cref="ElementExclusionReason.None" /> never appears here.</summary>
    public ElementExclusionReason Reason { get; }

    /// <summary>The ids of the type's instances, in collector order.</summary>
    public IReadOnlyList<long> InstanceIds => _instanceIds;

    /// <summary>How many instances the excluded type covers.</summary>
    public int InstanceCount => _instanceIds.Count;

    /// <summary>Adds another instance of the same type: the exclusion is a type-level decision.</summary>
    internal void AddInstance(long elementId) => _instanceIds.Add(elementId);
}
