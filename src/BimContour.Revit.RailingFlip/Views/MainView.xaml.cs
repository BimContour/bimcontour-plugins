using System.Windows;
using BimContour.Revit.RailingFlip.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.RailingFlip.Views;

/// <summary>
///     Represents the plugin window: modeless, Fluent-themed, the single «Ограждения» tab.
/// </summary>
public sealed partial class MainView
{
    private MainViewModel? _viewModel;

    public MainView()
    {
        InitializeComponent();

        // Тема, немодальное скрытие при закрытии и сохранение геометрии — из базового PluginWindow.

        // Как на кнопке ленты: иконка плагина и его локализованное имя.
        Title = RailingFlipPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(
            RailingTabViewControl.RailingsGrid,
            "RailingFlip",
            LoadSettings,
            SaveSettings);

        DataContextChanged += OnDataContextChanged;

        // Окно немодальное: пользователь может переключиться на другой документ, пока оно открыто.
        // Каждая активация сбрасывает строки чужого документа.
        Activated += (_, _) => _viewModel?.OnWindowActivated();
    }

    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is MainViewModel viewModel) _viewModel = viewModel;
    }
}
