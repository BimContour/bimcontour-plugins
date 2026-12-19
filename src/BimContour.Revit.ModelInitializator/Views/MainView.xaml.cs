using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ModelInitializator.Views;

/// <summary>
///     Represents the initializer window.
/// </summary>
public sealed partial class MainView
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="MainView" /> class.
    /// </summary>
    public MainView()
    {
        InitializeComponent();

        // Theme, modeless hide-on-close and geometry persistence come from the PluginWindow base.

        // Match the ribbon button: the plugin icon and its localized name.
        Title = ModelInitializatorPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
