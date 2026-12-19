using Autodesk.Revit.UI;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The «Создать по модели» action of the «Контекст проекта» tab: builds the model
///     parameterization file from the types that already carry a code, stores it in the shared
///     «Контексты моделей» folder and attaches a copy to the project context of the active document.
///     The model is read on the Revit thread, the writes go off the UI thread and both lists are
///     rebuilt afterwards, so the generated file is selected and ready for review, editing or
///     attaching to the other documents of the object.
/// </summary>
public sealed partial class ProjectContextTabViewModel
{
    /// <summary>
    ///     Gets or sets a value indicating whether the model parameterization file is being generated.
    ///     The «Создать по модели» button is unavailable while the collection runs.
    /// </summary>
    [ObservableProperty] private bool _isCreatingModelContext;

    /// <summary>
    ///     Gets a value indicating whether the «Создать по модели» button is available. The command
    ///     disables itself through <see cref="CreateModelContextCommand" />; the explicit flag keeps the
    ///     button state readable in the view.
    /// </summary>
    public bool CanCreateModelContextPlain => !IsCreatingModelContext;

    /// <summary>
    ///     Builds the parameterization file from the document's types that carry a code, saves it into
    ///     the shared model context library and copies it into the document's project context. A
    ///     repeated run rewrites the same file after the user confirms the overwrite; the confirmation
    ///     covers both places, so the library and the document never end up with different rules of the
    ///     same model.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCreateModelContext))]
    private async Task CreateModelContextAsync()
    {
        if (!EnsureActiveDocument("создать файл по модели")) return;

        var settings = _settings.Load();
        var parameterName = settings.ParameterName ?? string.Empty;
        var excludedCategories = ExcludedCategoryNames.Normalize(settings.ExcludedCategories);

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus("Откройте документ, чтобы создать файл по модели.", StatusMessageType.Error);
            return;
        }

        // The window is modeless: the file belongs to the document fixed here. A switch while the
        // snapshot is read aborts the action instead of writing the next document's context.
        var documentKey = DocumentKey;

        IsCreatingModelContext = true;
        SetStatus("Сбор параметризации модели…", StatusMessageType.Info);

        try
        {
            var (file, readError) = await BuildModelContextAsync(
                uiApplication, documentKey, parameterName, excludedCategories).ConfigureAwait(true);

            if (readError is not null)
            {
                _logger.LogWarning("AssignerClass: файл по модели не создан — {Reason}", readError);
                SetStatus(readError, StatusMessageType.Error);
                return;
            }

            if (file is null)
            {
                SetStatus(
                    "В модели нет типов с заполненным «Код по классификатору» — файл не создан.",
                    StatusMessageType.Error);
                return;
            }

            if (!string.Equals(DocumentKey, documentKey, StringComparison.Ordinal))
            {
                SetStatus(
                    "Документ переключился — файл по модели не создан, повторите действие.",
                    StatusMessageType.Error);
                return;
            }

            // The file is named after the active document, so the name is only known once the model
            // context is built: ask about the overwrite right before the save.
            if (IsKnownName(file.FileName) &&
                !_input.Confirm(
                    $"Файл «{file.FileName}» уже есть в контексте проекта или в «Контекстах моделей». Перезаписать его правилами модели?",
                    "Создать по модели"))
                return;

            var name = file.FileName;
            var content = file.Content;

            SetStatus($"Сохранение файла «{name}»…", StatusMessageType.Info);
            await Task.Run(() =>
            {
                _modelContextLibrary.SaveFile(name, content);
                _store.SaveFile(documentKey, name, content);
            }).ConfigureAwait(true);

            ReloadFiles();
            ReloadModelContexts();
            SelectCreatedFile(name);
            SelectLibraryFile(name);
            SetStatus(
                $"Файл «{name}» сохранён в «Контексты моделей» и подключён к контексту документа: {file.Summary}",
                StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "AssignerClass: не удалось создать файл параметризации по модели.");
            _notify.Error($"Не удалось создать файл по модели: {exception.Message}");
            SetStatus($"Не удалось создать файл по модели: {exception.Message}", StatusMessageType.Error);
        }
        finally
        {
            IsCreatingModelContext = false;
        }
    }

    /// <summary>
    ///     Reads the model on the Revit thread through the external event and returns the generated
    ///     file, or the reason it was not produced. The continuation resumes on the window's
    ///     dispatcher, so the store write and the list update stay on the UI thread.
    /// </summary>
    /// <param name="uiApplication">The session whose active document is read on the Revit thread.</param>
    /// <param name="documentKey">The document key fixed when the action started.</param>
    /// <param name="parameterName">The type parameter whose filled code marks an example.</param>
    /// <param name="excludedCategories">The categories left out of the AI classification.</param>
    /// <returns>
    ///     A task that represents the asynchronous read operation. The task result contains the
    ///     generated file, or the user-facing reason the file was not produced.
    /// </returns>
    private Task<(ModelContextFile? File, string? Error)> BuildModelContextAsync(
        UIApplication uiApplication,
        string documentKey,
        string parameterName,
        IReadOnlyList<string> excludedCategories)
    {
        var completion = new TaskCompletionSource<(ModelContextFile? File, string? Error)>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    completion.SetResult((null, "Активный документ закрыт — файл по модели не создан."));
                    return;
                }

                if (!string.Equals(DocumentIdentity.Key(document), documentKey, StringComparison.Ordinal))
                {
                    completion.SetResult(
                        (null, "Документ переключился — файл по модели не создан, повторите действие."));
                    return;
                }

                completion.SetResult(
                    (_modelContext.Build(document, parameterName, excludedCategories, DateTime.Now), null));
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });

        return completion.Task;
    }

    /// <summary>
    ///     Checks the document's user files for the generated name; the built-in rules row never
    ///     matches.
    /// </summary>
    private bool HasUserFile(string fileName) => Files.Any(row =>
        !row.IsBuiltIn && string.Equals(row.FileName, fileName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Whether the generated name already exists in the document's context or in the shared
    ///     library: once the overwrite is confirmed, both places get the new rules.
    /// </summary>
    private bool IsKnownName(string fileName) => HasUserFile(fileName) || _modelContextLibrary.Exists(fileName);

    /// <summary>Selects the generated file, so the tab shows the context that was just added.</summary>
    private void SelectCreatedFile(string fileName)
    {
        var file = Files.FirstOrDefault(row =>
            !row.IsBuiltIn && string.Equals(row.FileName, fileName, StringComparison.OrdinalIgnoreCase));

        if (file is not null) SelectedFile = file;
    }

    private bool CanCreateModelContext() => !IsCreatingModelContext;

    partial void OnIsCreatingModelContextChanged(bool value)
    {
        CreateModelContextCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanCreateModelContextPlain));
    }
}
