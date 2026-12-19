using System.Windows;
using BimContour.Revit.LinkedElementFinder.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.LinkedElementFinder.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, the search tab, the results and the
///     settings.
/// </summary>
public sealed partial class MainView
{
    private MainViewModel? _viewModel;

    /// <summary>Initializes the window and restores its persisted geometry.</summary>
    public MainView()
    {
        InitializeComponent();

        Title = LinkedElementFinderPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(SearchTabViewControl.SourcesGrid, "Search", LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(ResultsTabViewControl.ResultsGrid, "Results", LoadSettings, SaveSettings);

        DataContextChanged += OnDataContextChanged;

        // The window is modeless: the user may switch documents while it stays open. Every activation
        // asks the search tab to reload the source catalog when the document actually changed.
        Activated += (_, _) => _viewModel?.SearchTab.RefreshSourcesIfDocumentChanged();
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is not MainViewModel viewModel) return;

        _viewModel = viewModel;
        viewModel.SearchTab.WindowVisibility = SetWindowVisible;
    }

    private void SetWindowVisible(bool visible)
    {
        if (visible)
        {
            Show();
            Activate();
            return;
        }

        Hide();
    }
}
