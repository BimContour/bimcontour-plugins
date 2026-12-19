using System.IO;
using Autodesk.Revit.UI;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The library half of the «Справочники» tab: every way to fill the editor with a code set —
///     the active document, CSV/JSON import, the classifier table, the Uniformat catalog — plus load of the
///     saved sets. Delete and rename live in the LibrarySelection partial.
/// </summary>
public sealed partial class CodesLibraryTabViewModel
{
    [RelayCommand]
    private void Refresh()
    {
        RefreshLibrary();
        SetStatus($"Заготовок в библиотеке: {LibraryNames.Count}.", StatusMessageType.Info);
    }

    /// <summary>The folder the saved code sets live in; shown under the library list.</summary>
    [ObservableProperty] private string _libraryPath = string.Empty;

    [RelayCommand]
    private void Load()
    {
        if (!GuardUnsavedEdits()) return;

        var name = SelectedLibraryName;
        if (string.IsNullOrWhiteSpace(name))
        {
            SetStatus("Выберите заготовку библиотеки.", StatusMessageType.Error);
            return;
        }

        try
        {
            if (!SetEntries(_store.Read(name!), name)) return;
            SetStatus($"Загружена заготовка «{name}»: {CodeCount} кодов.", StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось загрузить заготовку «{Name}»", name);
            _notify.Error($"Не удалось загрузить заготовку «{name}»: {exception.Message}");
        }
    }

    [RelayCommand]
    private void LoadFromActiveDocument()
    {
        if (!GuardUnsavedEdits()) return;

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus("Откройте документ", StatusMessageType.Error);
            return;
        }

        var parameterName = _settings.Load().ParameterName;
        if (string.IsNullOrWhiteSpace(parameterName)) parameterName = AppSettings.DefaultParameterName;
        SetStatus("Чтение кодов из активного документа…", StatusMessageType.Info);

        // The document is taken on the Revit thread when the task runs — the active document at the
        // moment of the click, not a document captured when the window was opened.
        _revit.Post(() => LoadOnRevitThread(uiApplication, parameterName));
    }

    /// <summary>Reads the codes of every element type; runs on the Revit thread.</summary>
    private void LoadOnRevitThread(UIApplication uiApplication, string parameterName)
    {
        try
        {
            var document = uiApplication.ActiveUIDocument?.Document;
            if (document is null)
            {
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Откройте документ", StatusMessageType.Error));
                return;
            }

            var entries = CodeImportService.FromDocument(document, parameterName);
            _logger.LogInformation("Загружено кодов из активного документа: {Count}", entries.Count);

            _dispatcher.InvokeIfNeeded(() =>
            {
                if (!SetEntries(entries, libraryName: null)) return;
                SetStatus($"Загружено {entries.Count} кодов из активного документа.", StatusMessageType.Info);
            });
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось загрузить коды из активного документа");
            _notify.Error($"Не удалось загрузить коды из активного документа: {exception.Message}");
        }
    }

    [RelayCommand]
    private void Import()
    {
        if (!GuardUnsavedEdits()) return;

        var dialog = new OpenFileDialog
        {
            Title = "Импорт заготовки кодов",
            Filter = "CSV или JSON (*.csv;*.json)|*.csv;*.json|CSV (*.csv)|*.csv|JSON (*.json)|*.json",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            if (!SetEntries(CodeImportService.ReadFile(dialog.FileName), libraryName: null)) return;
            SetStatus($"Импортировано кодов: {CodeCount}.", StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось импортировать коды из «{File}»", dialog.FileName);
            _notify.Error(
                $"Не удалось импортировать «{Path.GetFileName(dialog.FileName)}»: {exception.Message}");
        }
    }

    [RelayCommand]
    private void CreateClassifierFromTable()
    {
        if (!GuardUnsavedEdits()) return;

        var dialog = new OpenFileDialog
        {
            Title = "Создать классификатор из таблицы",
            Filter = "Таблицы Excel (*.xlsx)|*.xlsx",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true) return;

        IReadOnlyList<CodeEntry> entries;
        try
        {
            entries = _tableReader.Read(dialog.FileName);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось прочитать таблицу «{File}»", dialog.FileName);
            _notify.Error($"Не удалось прочитать «{Path.GetFileName(dialog.FileName)}»: {exception.Message}");
            return;
        }

        if (entries.Count == 0)
        {
            SetStatus("В таблице нет строк с текстовым кодом классификатора.", StatusMessageType.Error);
            return;
        }

        var suggestedName = Path.GetFileNameWithoutExtension(dialog.FileName).Trim();
        var name = _input.Prompt("Создать классификатор", "Имя классификатора:", suggestedName);
        if (string.IsNullOrWhiteSpace(name)) return;

        name = name!.Trim();
        if (_store.Exists(name)
            && !_input.Confirm($"Классификатор «{name}» уже существует. Перезаписать?", "Создать классификатор"))
            return;

        try
        {
            _store.Save(name, entries);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось сохранить классификатор «{Name}»", name);
            _notify.Error($"Не удалось сохранить классификатор «{name}»: {exception.Message}");
            return;
        }

        RefreshLibrary();
        SelectedLibraryName = LibraryNames.FirstOrDefault(
            existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase));
        _loadedLibraryName = SelectedLibraryName ?? name;
        if (!SetEntries(entries, _loadedLibraryName)) return;
        SetStatus($"Классификатор «{name}» создан: {entries.Count} кодов.", StatusMessageType.Info);
    }

    [RelayCommand]
    private void LoadUniformat()
    {
        if (!GuardUnsavedEdits()) return;

        var entries = _uniformat.Entries;
        if (!SetEntries(entries, libraryName: null)) return;
        SetStatus($"Классификация Uniformat загружена: {entries.Count} кодов.", StatusMessageType.Info);
    }

    private void RefreshLibrary()
    {
        var previous = SelectedLibraryName;

        LibraryNames.Clear();
        try
        {
            foreach (var name in _store.ListNames())
                LibraryNames.Add(name);
            LibraryPath = _store.DirectoryPath;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось прочитать список заготовок");
            _notify.Error($"Не удалось прочитать библиотеку: {exception.Message}");
        }

        SelectedLibraryName = previous is null
            ? null
            : LibraryNames.FirstOrDefault(
                name => string.Equals(name, previous, StringComparison.OrdinalIgnoreCase));
    }
}
