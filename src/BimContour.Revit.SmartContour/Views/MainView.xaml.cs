using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.SmartContour.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, with the «Построение» and «Результаты»
///     tabs.
/// </summary>
public sealed partial class MainView
{
    public MainView()
    {
        InitializeComponent();

        // Match the ribbon button: the plugin icon and its localized name.
        Title = SmartContourPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
