using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     One row of the «Предпросмотр» table: the type's descriptor projected for the table, the planned
///     «Было/Стало» codes and the status the write step reports back into the row. The row stands for an
///     element type — the code is a type parameter — and keeps the descriptors of its instances, because
///     the write expansion applies the plan per instance. The descriptor values are read-only; only the
///     status, its reason and the checkbox change.
/// </summary>
public sealed partial class PreviewRowViewModel : ObservableObject
{
    public PreviewRowViewModel(
        ElementDescriptor descriptor,
        WritePlanRow planRow,
        IReadOnlyList<ElementDescriptor> instances)
    {
        Descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        PlanRow = planRow ?? throw new ArgumentNullException(nameof(planRow));
        Instances = instances ?? throw new ArgumentNullException(nameof(instances));
        _status = planRow.Status;
    }

    /// <summary>The collected descriptor this row shows: the descriptor of the type's first instance.</summary>
    public ElementDescriptor Descriptor { get; }

    /// <summary>The planned outcome this row shows.</summary>
    public WritePlanRow PlanRow { get; }

    /// <summary>The type's instances; the write plan expands the row's code onto all of them.</summary>
    public IReadOnlyList<ElementDescriptor> Instances { get; }

    /// <summary>The element id of the row's first instance.</summary>
    public long Id => Descriptor.ElementId;

    /// <summary>The human-readable element name shown in the «Имя» column.</summary>
    public string Name => Descriptor.ElementName ?? string.Empty;

    public string CategoryDisplayName => Descriptor.CategoryDisplayName;

    public string FamilyName => Descriptor.FamilyName;

    public string TypeName => Descriptor.TypeName;

    /// <summary>The code on the element's type before the write, or an empty string.</summary>
    public string WasCode => PlanRow.CurrentCode ?? string.Empty;

    /// <summary>The code the AI assigned, or an empty string when the element received none.</summary>
    public string NewCode => PlanRow.NewCode ?? string.Empty;

    /// <summary>How many instances of the type the plan covers.</summary>
    public int Count => Instances.Count;

    /// <summary>The planned outcome, replaced by the actual one after the write step.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel))]
    [NotifyPropertyChangedFor(nameof(IsDuplicateWarning))]
    private WriteStatus _status;

    /// <summary>Why the write failed, or an empty string.</summary>
    [ObservableProperty] private string _reason = string.Empty;

    /// <summary>
    ///     Whether the write step has already applied the row. The duplicate status reads
    ///     «Создан новый тип» after the write instead of the planned «Будет создан новый тип», and
    ///     the warning icon disappears.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel))]
    [NotifyPropertyChangedFor(nameof(IsDuplicateWarning))]
    private bool _isApplied;

    /// <summary>The localized status shown in the «Статус» column.</summary>
    public string StatusLabel => WriteStatusLabel.For(Status, IsApplied);

    /// <summary>Highlights a row whose planned write creates a type duplicate.</summary>
    public bool IsDuplicateWarning => Status == WriteStatus.DuplicatedType && !IsApplied;

    /// <summary>Whether the row is checked in the table; checked by default.</summary>
    [ObservableProperty] private bool _isSelected = true;

    /// <summary>Rewrites the row with the outcome of the write step.</summary>
    public void ApplyOutcome(WriteStatus status, string? reason)
    {
        IsApplied = true;
        Status = status;
        Reason = reason ?? string.Empty;
    }
}
