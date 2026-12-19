using System;
using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     A row of the parameters table: a shared parameter from the ФОП together with its presence in the
///     document and its binding kind. The ФОП fields (name, data type, group, description and flags) are
///     editable and saved back to the file by the owning view model.
/// </summary>
public sealed partial class ParameterItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private ParameterTargetGroup _targetGroup = ParameterTargetGroup.Other;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PartialReason))]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PartialReason))]
    private string _dataType;

    [ObservableProperty]
    private string _group;

    [ObservableProperty]
    private string _description;

    [ObservableProperty]
    private bool _visible;

    [ObservableProperty]
    private bool _userModifiable;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(PartialReason))]
    private ParameterPresence _presence;

    [ObservableProperty]
    private string _bindingKind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PartialReason))]
    private string _existingTypeLabel;

    /// <summary>
    ///     A diagnostic note about the parameter in the document: a name damaged by a wrongly encoded
    ///     ФОП or a parameter re-created under another GUID. <see langword="null" /> when the document
    ///     matches the ФОП.
    /// </summary>
    [ObservableProperty]
    private string? _projectNote;

    /// <summary>
    ///     Creates a row for a ФОП parameter.
    /// </summary>
    public ParameterItemViewModel(
        SharedParameterDefinition parameter,
        ParameterPresence presence,
        string bindingKind,
        string existingTypeLabel,
        ParameterTargetGroup targetGroup = ParameterTargetGroup.Other)
    {
        Parameter = parameter;
        _presence = presence;
        _bindingKind = bindingKind;
        _existingTypeLabel = existingTypeLabel;
        _targetGroup = targetGroup;

        _name = parameter.Name;
        _dataType = parameter.DataType;
        _group = parameter.Group;
        _description = parameter.Description;
        _visible = parameter.Visible;
        _userModifiable = parameter.UserModifiable;
    }

    /// <summary>
    ///     The definition as last read from (or written to) the ФОП; the baseline for dirty detection.
    /// </summary>
    public SharedParameterDefinition Parameter { get; }

    public Guid Guid => Parameter.Guid;

    public string DataCategory => Parameter.DataCategory;

    public string StatusText => Presence switch
    {
        ParameterPresence.FullyCorrect => "✅ Полностью верный",
        ParameterPresence.PartiallyCorrect => "⚠️ Частично верный",
        ParameterPresence.Duplicate => "🔁 Дублирующийся",
        _ => "❌ Отсутствует"
    };

    /// <summary>
    ///     Why the parameter is only partially correct, for the status click-through.
    /// </summary>
    public string PartialReason => Presence == ParameterPresence.PartiallyCorrect
        ? $"Имя «{Name}» уже есть в проекте, но тип данных отличается: в ФОП — «{DataType}», в проекте — «{ExistingTypeLabel}»."
        : string.Empty;

    /// <summary>
    ///     Whether any editable ФОП field differs from the last-read baseline.
    /// </summary>
    public bool IsModified =>
        !string.Equals(Name, Parameter.Name, StringComparison.Ordinal)
        || !string.Equals(DataType, Parameter.DataType, StringComparison.Ordinal)
        || !string.Equals(Group, Parameter.Group, StringComparison.Ordinal)
        || !string.Equals(Description, Parameter.Description, StringComparison.Ordinal)
        || Visible != Parameter.Visible
        || UserModifiable != Parameter.UserModifiable;

    /// <summary>
    ///     Rebuilds the definition from the current editable fields.
    /// </summary>
    public SharedParameterDefinition ToDefinition()
        => new SharedParameterDefinition(Parameter.Guid, Name, DataType, Parameter.DataCategory, Group, Description, Visible, UserModifiable);
}
