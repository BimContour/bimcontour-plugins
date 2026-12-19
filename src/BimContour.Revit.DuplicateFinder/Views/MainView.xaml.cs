using System.Windows;
using BimContour.Revit.DuplicateFinder.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.DuplicateFinder.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, the check tab and the results.
/// </summary>
public sealed partial class MainView
{
    private MainViewModel? _viewModel;

    /// <summary>Initializes the window and restores its persisted geometry.</summary>
    public MainView()
    {
        InitializeComponent();

        Title = DuplicateFinderPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(ResultsTabViewControl.ResultsGrid, "Results", LoadSettings, SaveSettings);

        DataContextChanged += OnDataContextChanged;

        // The window is modeless: the user may switch documents while it stays open. Every
        // activation drops the rows of another document.
        Activated += (_, _) => _viewModel?.OnWindowActivated();
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is MainViewModel viewModel) _viewModel = viewModel;
    }
}
