using System.IO;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.Ui.Settings;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Creates and edits the file of shared parameters (ФОП): browsing, creating, adding,
///     removing and saving its definitions. The table rows are the editable copy of the file and
///     the owning <see cref="ParametersViewModel" /> refreshes the document state afterwards.
/// </summary>
public sealed partial class SharedParameterFileEditor
{
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly NotificationService _notify;
    private readonly SharedParameterDialogService _dialog;
    private readonly SharedParameterFileWriter _writer = new SharedParameterFileWriter();
    private readonly ILogger _logger;
    private readonly Func<IReadOnlyList<ParameterItemViewModel>> _allItems;
    private readonly Func<IReadOnlyList<ParameterItemViewModel>> _selectedItems;
    private readonly Func<string> _getPath;
    private readonly Action<string> _setPath;
    private readonly Action _refresh;
    private readonly Func<bool> _hasReadFile;

    public SharedParameterFileEditor(
        JsonSettingsStore<AppSettings> settings,
        NotificationService notify,
        SharedParameterDialogService dialog,
        ILogger logger,
        Func<IReadOnlyList<ParameterItemViewModel>> allItems,
        Func<IReadOnlyList<ParameterItemViewModel>> selectedItems,
        Func<string> getPath,
        Action<string> setPath,
        Action refresh,
        Func<bool> hasReadFile)
    {
        _settings = settings;
        _notify = notify;
        _dialog = dialog;
        _logger = logger;
        _allItems = allItems;
        _selectedItems = selectedItems;
        _getPath = getPath;
        _setPath = setPath;
        _refresh = refresh;
        _hasReadFile = hasReadFile;
    }

    [RelayCommand]
    private void Browse()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Выберите файл общих параметров (ФОП)",
            Filter = "Файл общих параметров (*.txt)|*.txt|Все файлы (*.*)|*.*"
        };

        var currentPath = _getPath();
        if (!string.IsNullOrEmpty(currentPath) && File.Exists(currentPath))
            dialog.FileName = currentPath;

        if (dialog.ShowDialog() != true) return;

        _setPath(dialog.FileName);

        var settings = _settings.Load();
        settings.SharedParameterFilePath = dialog.FileName;
        _settings.Save(settings);

        _refresh();
    }

    [RelayCommand]
    private void Create()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Создать файл общих параметров (ФОП)",
            Filter = "Файл общих параметров (*.txt)|*.txt|Все файлы (*.*)|*.*",
            FileName = "ФОП.txt"
        };

        if (dialog.ShowDialog() != true) return;
        var newPath = dialog.FileName;

        _logger.LogInformation("Создание ФОП {Path} (источник: {Source})", newPath, _getPath());

        if (!TryCopyOrCreate(newPath)) return;

        _logger.LogInformation("Файл ФОП готов: {Path}", newPath);
        SavePathToSettings(newPath);
        TrySetPath(newPath);
        TryRefresh();

        _notify.Info($"ФОП создан: {newPath}");
    }

    [RelayCommand]
    private void Add()
    {
        var path = EnsureFilePath();
        if (path is null) return;

        var input = _dialog.Prompt(ParametersTableViewModel.DataTypes);
        if (input is null) return;

        if (_allItems().Any(item => string.Equals(item.Name, input.Name, StringComparison.OrdinalIgnoreCase)))
        {
            _notify.Error($"Параметр «{input.Name}» уже есть в ФОП.");
            return;
        }

        var definitions = BuildDefinitions();
        if (definitions is null) return;

        definitions.Add(new SharedParameterDefinition(
            Guid.NewGuid(), input.Name, input.DataType, string.Empty, SharedParameterFileWriter.DefaultGroup, input.Description));

        if (!WriteFile(path, definitions)) return;

        _refresh();
        _notify.Info($"Параметр «{input.Name}» добавлен в ФОП.");
    }

    [RelayCommand]
    private void SaveFop()
    {
        var path = EnsureFilePath();
        if (path is null) return;

        var definitions = BuildDefinitions();
        if (definitions is null) return;

        if (!WriteFile(path, definitions)) return;

        _refresh();
        _notify.Info($"ФОП сохранён: {definitions.Count} параметров.");
    }

    [RelayCommand]
    private void DeleteFromFop()
    {
        var path = EnsureFilePath();
        if (path is null) return;

        var selected = _selectedItems();
        if (selected.Count == 0)
        {
            _notify.Info("Не выбрано ни одного параметра.");
            return;
        }

        var removed = new HashSet<Guid>(selected.Select(item => item.Guid));
        var definitions = BuildDefinitions();
        if (definitions is null) return;

        var remaining = definitions.Where(definition => !removed.Contains(definition.Guid)).ToList();

        if (!WriteFile(path, remaining)) return;

        _refresh();
        _notify.Info($"Удалено параметров из ФОП: {selected.Count}.");
    }

    private bool TryCopyOrCreate(string newPath)
    {
        var currentPath = _getPath();
        try
        {
            if (File.Exists(currentPath)
                && !string.Equals(currentPath, newPath, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(currentPath, newPath, overwrite: true);
            }
            else if (!File.Exists(newPath))
            {
                File.WriteAllText(newPath, _writer.WriteEmpty(), SharedParameterFileEncoding.Ansi);
            }

            return true;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Не удалось создать ФОП {Path}", newPath);
            _notify.Error($"Не удалось создать ФОП: {exception.Message}");
            return false;
        }
    }

    private void SavePathToSettings(string newPath)
    {
        try
        {
            var settings = _settings.Load();
            settings.SharedParameterFilePath = newPath;
            _settings.Save(settings);
            _logger.LogInformation("Настройки сохранены");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Не удалось сохранить настройки после создания ФОП");
        }
    }

    private void TrySetPath(string newPath)
    {
        try
        {
            _setPath(newPath);
            _logger.LogInformation("Путь обновлён в UI");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Не удалось обновить путь в UI");
        }
    }

    private void TryRefresh()
    {
        try
        {
            _refresh();
            _logger.LogInformation("Refresh завершён");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Refresh после создания ФОП завершился ошибкой");
        }
    }

    private string? EnsureFilePath()
    {
        var path = _getPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            _notify.Error("Не задан файл ФОП. Используйте «Обзор…» или «Создать ФОП…».");
            return null;
        }

        if (!File.Exists(path))
        {
            _notify.Error($"Файл ФОП не найден: {path}");
            return null;
        }

        return path;
    }

    private bool WriteFile(string path, IReadOnlyList<SharedParameterDefinition> definitions)
    {
        // Writing before the file was read would replace it with the rows only and lose every
        // parameter the table does not show.
        if (!_hasReadFile())
        {
            _notify.Error("ФОП не прочитан — сохранять нечего. Сначала выполните «Обновить» и убедитесь, что таблица заполнена.");
            return false;
        }

        _logger.LogInformation("Запись ФОП {Path} ({Count} параметров)", path, definitions.Count);
        File.WriteAllText(path, _writer.Write(definitions), SharedParameterFileEncoding.Ansi);
        return true;
    }

    /// <summary>
    ///     Builds definitions from the current editable fields, validating names. Returns <see langword="null" />
    ///     after showing an error.
    /// </summary>
    private List<SharedParameterDefinition>? BuildDefinitions()
    {
        var items = _allItems();
        if (items.Any(item => string.IsNullOrWhiteSpace(item.Name)))
        {
            _notify.Error("Имя параметра не может быть пустым.");
            return null;
        }

        var duplicate = items
            .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            _notify.Error($"Имя параметра «{duplicate.Key}» повторяется в ФОП.");
            return null;
        }

        return items.Select(item => item.ToDefinition()).ToList();
    }
}
