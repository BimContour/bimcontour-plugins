using System.Windows;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CodeSchedules.Views;

/// <summary>
///     The «Старые спецификации» page: the original five tabs with the window's per-tab geometry
///     persistence, which used to be attached to the window's single tab control. The attachment
///     names the plugin window, so the old tabs keep their per-tab window sizes in the pages layout.
/// </summary>
public sealed partial class OldSpecificationsPageView
{
    private bool _perTabAttached;

    public OldSpecificationsPageView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_perTabAttached) return;

        var window = Window.GetWindow(this);
        if (window is null) return;

        WindowStatePersistence.AttachPerTab(window, OldTabs, LoadSettings, SaveSettings);
        _perTabAttached = true;
    }

    private static UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    private static void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
