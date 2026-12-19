using System.Windows;
using BimContour.Revit.ModelComparer.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ModelComparer.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, the comparison, the dashboard and the
///     results.
/// </summary>
public sealed partial class MainView
{
    private MainViewModel? _viewModel;

    /// <summary>Initializes the window and restores its persisted geometry.</summary>
    public MainView()
    {
        InitializeComponent();

        // Theme, modeless hide-on-close and geometry persistence come from the PluginWindow base.

        // Match the ribbon button: the plugin icon and its localized name.
        Title = ModelComparerPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);

        // The «Связь» column was inserted in the middle of the results grid: the widths are persisted by
        // column index, so the widths saved under the old prefix would land on the shifted columns. The
        // new prefix starts the widths from the XAML defaults once.
        ColumnWidthsPersistence.Track(ResultsTabViewControl.ResultsGrid, "ResultsV2", LoadSettings, SaveSettings);

        DataContextChanged += OnDataContextChanged;

        // The window is modeless: the user may open or close documents while it stays visible. Every
        // activation reloads the document list; the comparison results are kept on purpose.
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
