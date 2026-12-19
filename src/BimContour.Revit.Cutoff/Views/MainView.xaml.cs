using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Cutoff.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, three tabs of the cutoff workflow.
/// </summary>
public sealed partial class MainView
{
    /// <summary>Initializes the window and restores its persisted geometry.</summary>
    public MainView()
    {
        InitializeComponent();

        Title = CutoffPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(ResultsTabViewControl.ResultsGrid, "Results", LoadSettings, SaveSettings);
    }

    protected override UiSettings LoadSettings()
    {
        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        var settings = store.Load();
        if (settings.TabLayoutVersion >= 1) return settings;

        settings.TabWindowStates?.Clear();
        settings.TabLayoutVersion = 1;
        store.Save(settings);
        return settings;
    }

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
