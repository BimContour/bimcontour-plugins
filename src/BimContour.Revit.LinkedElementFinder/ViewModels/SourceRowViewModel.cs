using BimContour.Revit.LinkedElementFinder.Services.Abstractions;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     One row of the source table on the «Поиск» tab: a linked model or the current document, with
///     its checkbox selection and its loaded state.
/// </summary>
public sealed partial class SourceRowViewModel : ObservableObject
{
    [ObservableProperty] private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateLabel))]
    [NotifyPropertyChangedFor(nameof(ActionLabel))]
    [NotifyPropertyChangedFor(nameof(CanLoad))]
    private bool _isLoaded;

    /// <summary>Creates the row from a catalog item.</summary>
    public SourceRowViewModel(LinkSourceItem item)
    {
        Key = item.Key;
        Name = item.Name;
        IsHostDocument = item.IsHostDocument;
        _isLoaded = item.IsLoaded;
    }

    /// <summary>The stable source key used by the search request.</summary>
    public string Key { get; }

    /// <summary>The source name shown in the table.</summary>
    public string Name { get; }

    /// <summary>Whether the source is the current document itself.</summary>
    public bool IsHostDocument { get; }

    /// <summary>«Связь» or «Текущий документ», shown in the type column.</summary>
    public string TypeLabel => IsHostDocument ? "Текущий документ" : "Связь";

    /// <summary>«Загружена» or «Не загружена», shown in the state column.</summary>
    public string StateLabel => IsLoaded ? "Загружена" : "Не загружена";

    /// <summary>The row action label; only an unloaded link has one.</summary>
    public string ActionLabel => CanLoad ? "Загрузить" : string.Empty;

    /// <summary>Whether this row can trigger loading of its link.</summary>
    public bool CanLoad => !IsHostDocument && !IsLoaded;
}
