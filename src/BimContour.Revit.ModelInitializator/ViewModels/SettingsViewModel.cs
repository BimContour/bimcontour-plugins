using System.IO;
using System.Windows.Forms;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Represents the data and commands of the settings tab.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly NotificationService _notify;

    [ObservableProperty]
    private string _libraryPath = string.Empty;

    public SettingsViewModel(JsonSettingsStore<AppSettings> store, NotificationService notify)
    {
        _store = store;
        _notify = notify;
        _libraryPath = store.Load().LibraryPath;
    }

    [RelayCommand]
    private void Browse()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Выберите каталог библиотеки эталонов"
        };

        if (Directory.Exists(LibraryPath))
            dialog.SelectedPath = LibraryPath;
        else if (Directory.Exists(AppSettings.DefaultLibraryPath))
            dialog.SelectedPath = AppSettings.DefaultLibraryPath;

        if (dialog.ShowDialog() == DialogResult.OK)
            LibraryPath = dialog.SelectedPath;
    }

    [RelayCommand]
    private void Save()
    {
        // Load-modify-save: replacing the whole object would wipe the persisted window geometry,
        // column widths, shared parameter file and parameter groups.
        var settings = _store.Load();
        settings.LibraryPath = LibraryPath;
        _store.Save(settings);
        _notify.Info("Настройки сохранены.");
    }
}
