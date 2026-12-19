using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.SectionParameter.ViewModels;

/// <summary>
///     One row of the form table: whether the form participates and its name — the value written
///     into the target parameter and the name of the form's check view. The name is read from the
///     document (the form's Revit name), so it is not editable here.
/// </summary>
public sealed partial class FormRowViewModel : ObservableObject
{
    public FormRowViewModel(string key, string name, bool isIncluded)
    {
        Key = key;
        Name = name;
        _isIncluded = isIncluded;
    }

    /// <summary>The form's stable key (its UniqueId), used to persist the row.</summary>
    public string Key { get; }

    /// <summary>The form's name read from the document.</summary>
    public string Name { get; }

    [ObservableProperty] private bool _isIncluded;
}
