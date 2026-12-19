using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.LevelParameter.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, the setup and run tabs, the two level
///     view tabs and the results.
/// </summary>
public sealed partial class MainView
{
    public MainView()
    {
        InitializeComponent();

        // Theme, modeless hide-on-close and geometry persistence come from the PluginWindow base.

        // Match the ribbon button: the plugin icon and its localized name.
        Title = LevelParameterPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
