using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     Represents the «Настройки» tab: the 3D view behaviour and the source defaults. The settings are
///     read from and written into <see cref="AppSettings" />; window geometry and the search state are
///     owned by the window and the «Поиск» tab.
/// </summary>
public sealed partial class SettingsTabViewModel : ObservableObject
{
    private const string DefaultViewName = "Поиск в связях";

    private readonly ILogger<SettingsTabViewModel> _logger;

    [ObservableProperty] private string _viewName = DefaultViewName;
    [ObservableProperty] private bool _oneViewPerElement;
    [ObservableProperty] private double _sectionBoxPaddingMm = 500;
    [ObservableProperty] private double _minimumSectionExtentMm = 200;
    [ObservableProperty] private bool _hideOtherLinks = true;
    [ObservableProperty] private bool _isolateCategory;
    [ObservableProperty] private bool _openViewAfterSearch = true;
    [ObservableProperty] private bool _includeHostDocumentByDefault;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isError;

    /// <summary>Creates the tab view model.</summary>
    public SettingsTabViewModel(ILogger<SettingsTabViewModel> logger)
    {
        _logger = logger;
    }

    /// <summary>Fills the form from the loaded settings; called on every window open.</summary>
    public void Load(AppSettings settings)
    {
        ViewName = string.IsNullOrWhiteSpace(settings.ViewName) ? DefaultViewName : settings.ViewName;
        OneViewPerElement = settings.OneViewPerElement;
        SectionBoxPaddingMm = settings.SectionBoxPaddingMm;
        MinimumSectionExtentMm = settings.MinimumSectionExtentMm;
        HideOtherLinks = settings.HideOtherLinks;
        IsolateCategory = settings.IsolateCategory;
        OpenViewAfterSearch = settings.OpenViewAfterSearch;
        IncludeHostDocumentByDefault = settings.IncludeHostDocumentByDefault;

        StatusMessage = "Изменения применяются к следующему поиску и открытию 3D-вида.";
        IsError = false;

        _logger.LogDebug("LinkedElementFinder: настройки загружены.");
    }

    /// <summary>Writes the form into the settings; the search state and the geometry stay untouched.</summary>
    public void ApplyTo(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(ViewName)) settings.ViewName = ViewName.Trim();
        settings.OneViewPerElement = OneViewPerElement;
        settings.SectionBoxPaddingMm = SectionBoxPaddingMm;
        settings.MinimumSectionExtentMm = MinimumSectionExtentMm;
        settings.HideOtherLinks = HideOtherLinks;
        settings.IsolateCategory = IsolateCategory;
        settings.OpenViewAfterSearch = OpenViewAfterSearch;
        settings.IncludeHostDocumentByDefault = IncludeHostDocumentByDefault;
    }
}
