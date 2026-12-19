using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     Represents the «Настройки» tab: the classifier code parameter name and the creation behavior.
/// </summary>
public sealed partial class SettingsTabViewModel : StatusViewModelBase
{
    private readonly JsonSettingsStore<AppSettings> _settingsStore;

    [ObservableProperty] private string _codeParameterName = AppSettings.DefaultCodeParameterName;
    [ObservableProperty] private string _multiCategoryCodeParameterName = AppSettings.DefaultMultiCategoryCodeParameterName;
    [ObservableProperty] private bool _skipExistingSchedules = true;

    public SettingsTabViewModel(JsonSettingsStore<AppSettings> settingsStore)
    {
        _settingsStore = settingsStore;
    }

    /// <summary>Loads the saved settings.</summary>
    public void Initialize() => LoadSettings();

    [RelayCommand]
    private void Save()
    {
        if (string.IsNullOrWhiteSpace(CodeParameterName))
        {
            SetStatus("Имя параметра кода не может быть пустым.", StatusMessageType.Error);
            return;
        }

        if (string.IsNullOrWhiteSpace(MultiCategoryCodeParameterName))
        {
            SetStatus("Имя параметра кода для мультикатегорийных спецификаций не может быть пустым.", StatusMessageType.Error);
            return;
        }

        var settings = _settingsStore.Load();
        settings.CodeParameterName = CodeParameterName.Trim();
        settings.MultiCategoryCodeParameterName = MultiCategoryCodeParameterName.Trim();
        settings.SkipExistingSchedules = SkipExistingSchedules;
        _settingsStore.Save(settings);

        SetStatus("Настройки сохранены.", StatusMessageType.Info);
    }

    private void LoadSettings()
    {
        var settings = _settingsStore.Load();
        CodeParameterName = string.IsNullOrWhiteSpace(settings.CodeParameterName)
            ? AppSettings.DefaultCodeParameterName
            : settings.CodeParameterName;
        MultiCategoryCodeParameterName = string.IsNullOrWhiteSpace(settings.MultiCategoryCodeParameterName)
            ? AppSettings.DefaultMultiCategoryCodeParameterName
            : settings.MultiCategoryCodeParameterName;
        SkipExistingSchedules = settings.SkipExistingSchedules;
    }
}
