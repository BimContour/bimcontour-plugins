using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ElementVolume.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, the settings and calculation tabs.
/// </summary>
public sealed partial class MainView
{
    public MainView()
    {
        InitializeComponent();

        // Тема, немодальное скрытие при закрытии и сохранение геометрии — из базового PluginWindow.

        // Как на кнопке ленты: иконка плагина и его локализованное имя.
        Title = ElementVolumePlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(
            CalculationTabViewControl.VolumeGrid,
            "ElementVolumeCalculation",
            LoadSettings,
            SaveSettings);
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
