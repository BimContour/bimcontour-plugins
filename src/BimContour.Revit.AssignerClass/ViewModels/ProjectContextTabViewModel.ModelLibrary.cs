using System.Diagnostics;
using System.IO;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The shared «Контексты моделей» panel of the «Контекст проекта» tab: lists the rules generated
///     from the models and attaches a selected file to the project context of the active document.
///     The folder belongs to the library, not to a document, so the list stays the same on a document
///     switch and only the attach action needs an open document.
/// </summary>
public sealed partial class ProjectContextTabViewModel
{
    /// <summary>
    ///     Tooltip of the «Подключить к документу» button: the command is disabled without a selected
    ///     library file, and a static tooltip would not say what to do first.
    /// </summary>
    public string AttachModelContextHint => SelectedModelContext is null
        ? "Выберите файл в списке «Контексты моделей», чтобы подключить его к контексту документа"
        : "Скопировать выбранный файл в контекст проекта активного документа";

    /// <summary>Refills the shared list; a refresh does not depend on the open document.</summary>
    [RelayCommand]
    private void RefreshModelContexts()
    {
        ReloadModelContexts();
        SetStatus(ModelContextsStatusText(), StatusMessageType.Info);
    }

    /// <summary>
    ///     Copies the selected shared file into the project context of the active document, so the
    ///     rules generated in another model take part in this document's prompt. The file already in
    ///     the document is replaced only after confirmation, as in «Добавить файлы…».
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAttachModelContext))]
    private async Task AttachModelContextAsync()
    {
        if (!EnsureActiveDocument("подключить контекст модели")) return;

        var file = SelectedModelContext;
        if (file is null) return;

        var key = DocumentKey;
        var name = file.FileName;

        if (HasUserFile(name) &&
            !_input.Confirm(
                $"Файл «{name}» уже есть в контексте проекта. Заменить его версией из «Контекстов моделей»?",
                "Подключить контекст модели"))
            return;

        SetStatus($"Подключение файла «{name}»…", StatusMessageType.Info);

        try
        {
            var path = _modelContextLibrary.FilePath(name);
            await Task.Run(() => _store.AddFiles(key, new[] { path })).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось подключить контекст модели «{File}»", name);
            _notify.Error($"Не удалось подключить файл «{name}»: {exception.Message}");
            SetStatus($"Не удалось подключить файл «{name}».", StatusMessageType.Error);
            return;
        }

        ReloadFiles();
        SelectCreatedFile(name);
        SetStatus($"Файл «{name}» подключён к контексту документа.", StatusMessageType.Info);
    }

    /// <summary>
    ///     Opens the shared folder in Explorer: the user manages the files that accumulate there
    ///     directly, and a generated copy that is no longer needed is removed the same way.
    /// </summary>
    [RelayCommand]
    private void OpenModelContextsFolder()
    {
        var directory = _modelContextLibrary.DirectoryPath;

        try
        {
            Directory.CreateDirectory(directory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось открыть папку «Контексты моделей»");
            _notify.Error($"Не удалось открыть папку «Контексты моделей»: {exception.Message}");
        }
    }

    /// <summary>
    ///     Refills the shared list, keeping the selected file when it still exists and falling back to
    ///     the newest file otherwise. A folder that cannot be read leaves an empty list and reports the
    ///     reason once; the document files stay untouched.
    /// </summary>
    private void ReloadModelContexts()
    {
        var selectedName = SelectedModelContext?.FileName;
        ModelContextsFolder = _modelContextLibrary.DirectoryPath;
        ModelContexts.Clear();

        IReadOnlyList<ModelContextLibraryFile> files;
        try
        {
            files = _modelContextLibrary.ListFiles();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось прочитать список «Контекстов моделей»");
            _notify.Error($"Не удалось прочитать «Контексты моделей»: {exception.Message}");
            ModelContextsCount = 0;
            SelectedModelContext = null;
            return;
        }

        foreach (var file in files)
            ModelContexts.Add(new ModelContextLibraryFileViewModel(file));

        ModelContextsCount = files.Count;
        SelectedModelContext = FindModelContext(selectedName) ?? ModelContexts.FirstOrDefault();
    }

    /// <summary>Selects the library file with the given name, when it is still listed.</summary>
    private void SelectLibraryFile(string fileName)
    {
        var file = FindModelContext(fileName);
        if (file is not null) SelectedModelContext = file;
    }

    private ModelContextLibraryFileViewModel? FindModelContext(string? fileName) => fileName is null
        ? null
        : ModelContexts.FirstOrDefault(
            row => string.Equals(row.FileName, fileName, StringComparison.OrdinalIgnoreCase));

    private bool CanAttachModelContext() => SelectedModelContext is not null;

    private string ModelContextsStatusText() => ModelContextsCount == 0
        ? "Общая папка «Контексты моделей» пуста: файлы создаёт кнопка «Создать по модели»."
        : $"Файлов в «Контекстах моделей»: {ModelContextsCount}.";

    partial void OnSelectedModelContextChanged(ModelContextLibraryFileViewModel? value)
    {
        AttachModelContextCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(AttachModelContextHint));
    }

    partial void OnModelContextsCountChanged(int value) => OnPropertyChanged(nameof(ShowModelContextsEmptyHint));
}
