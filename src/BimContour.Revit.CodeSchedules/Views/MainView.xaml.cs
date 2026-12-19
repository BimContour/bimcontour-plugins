using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CodeSchedules.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, with the vertical page navigation.
///     The pages and their tabs live in their own views; this window owns only the title bar and
///     the geometry persistence that the <c>PluginWindow</c> base drives.
/// </summary>
public sealed partial class MainView
{
    public MainView()
    {
        InitializeComponent();

        // Theme, modeless hide-on-close and geometry persistence come from the PluginWindow base.

        // Match the ribbon button: the plugin icon and its localized name.
        Title = CodeSchedulesPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
