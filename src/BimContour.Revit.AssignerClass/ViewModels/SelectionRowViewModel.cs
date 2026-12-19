using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Services;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     One row of the «Выбор» tab: the collected element type projected for the table and the checkbox
///     state that marks the type for the AI run. All values are read-only, so the rows are cheap to
///     create in bulk; the code is a type parameter, so a row stands for the type and its instances.
/// </summary>
public sealed partial class SelectionRowViewModel : ObservableObject
{
    public SelectionRowViewModel(ElementTypeSnapshot type)
    {
        Type = type ?? throw new ArgumentNullException(nameof(type));
    }

    /// <summary>The collected type this row shows.</summary>
    public ElementTypeSnapshot Type { get; }

    /// <summary>The descriptor sent to the AI for this type.</summary>
    public ElementDescriptor Descriptor => Type.Descriptor;

    /// <summary>The stable identity of the row across re-collections: the type's unique id.</summary>
    public string TypeKey => Descriptor.TypeId;

    /// <summary>The ids of the type's instances; the «Выделить в модели» action shows them.</summary>
    public IReadOnlyList<long> InstanceIds => Type.InstanceIds;

    /// <summary>The human-readable name shown in the «Имя» column (the first instance's name).</summary>
    public string Name => Descriptor.ElementName ?? string.Empty;

    public string CategoryDisplayName => Descriptor.CategoryDisplayName;

    public string FamilyName => Descriptor.FamilyName;

    public string TypeName => Descriptor.TypeName;

    /// <summary>The code currently set on the type, or an empty string.</summary>
    public string Code => Descriptor.CurrentTypeCode ?? string.Empty;

    /// <summary>How many instances of the type the run would cover.</summary>
    public int Count => Type.InstanceCount;

    /// <summary>Whether the type is included in the AI run.</summary>
    [ObservableProperty] private bool _isSelected;
}
