using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.SmartMarks.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, with the «Расстановка» and «Результаты»
///     tabs.
/// </summary>
public sealed partial class MainView
{
    /// <summary>Creates the window.</summary>
    public MainView()
    {
        InitializeComponent();

        // Match the ribbon button: the plugin icon and its localized name.
        Title = SmartMarksPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
    }

    /// <inheritdoc />
    protected override UiSettings LoadSettings() =>
        Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    /// <inheritdoc />
    protected override void SaveSettings(UiSettings settings) =>
        Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
