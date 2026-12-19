using System;
using System.Windows;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.WallByFace.ViewModels;

namespace BimContour.Revit.WallByFace.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, the setup tab and the results.
/// </summary>
public sealed partial class MainView
{
    private MainViewModel? _viewModel;

    /// <summary>Initializes the window and restores its persisted geometry.</summary>
    public MainView()
    {
        InitializeComponent();

        Title = WallByFacePlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(ResultsTabViewControl.ResultsGrid, "Results", LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(PresetsTabViewControl.PresetsGrid, "Presets", LoadSettings, SaveSettings);

        DataContextChanged += OnDataContextChanged;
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
