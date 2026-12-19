using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.MullionMerge.Views;

public sealed partial class MainView
{
    public MainView()
    {
        InitializeComponent();
        Title = MullionMergePlugin.DisplayName;
        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
