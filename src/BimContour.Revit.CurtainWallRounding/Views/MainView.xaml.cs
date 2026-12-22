using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CurtainWallRounding.Views;

/// <summary>
///     The plugin window: modeless, Fluent-themed, with the «Округление» and «Результаты» tabs.
/// </summary>
public sealed partial class MainView
{
    public MainView()
    {
        InitializeComponent();

        // Theme, modeless hide-on-close and geometry persistence come from the PluginWindow base.
        Title = CurtainWallRoundingPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
