using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     File-list plumbing of the «Контекст проекта» tab: guarding against a missing document,
///     copying the picked files into the document folder and rebuilding the list from the store.
///     The built-in rules row is always first, so the list is never empty.
/// </summary>
public sealed partial class ProjectContextTabViewModel
{
    /// <summary>
    ///     Runs a command against the currently active document. The window is modeless and may
    ///     outlive a document switch, so the list, the selection and the edited text belong to the
    ///     previous document until they are reinitialized for the new one.
    /// </summary>
    private bool EnsureActiveDocument(string action)
    {
        var key = DocumentIdentity.Key(_uiApplication?.ActiveUIDocument?.Document);

        if (key is null || key.Length == 0)
        {
            DocumentKey = string.Empty;
            ClearFiles();
            SetStatus($"Откройте документ, чтобы {action}.", StatusMessageType.Error);
            return false;
        }

        if (string.Equals(DocumentKey, key, StringComparison.Ordinal)) return true;

        DocumentKey = key;
        ClearFiles();
        ReloadFiles();
        return true;
    }

    /// <summary>
    ///     Copies the picked files one by one so one unavailable source does not drop the rest; the
    ///     failed names are collected for a single notification.
    /// </summary>
    private int CopyFiles(string key, IReadOnlyList<string> paths, List<string> failures)
    {
        var added = 0;

        foreach (var path in paths)
        {
            try
            {
                _store.AddFiles(key, new[] { path });
                added++;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Не удалось добавить файл контекста «{File}»", path);
                failures.Add($"{Path.GetFileName(path)}: {exception.Message}");
            }
        }

        return added;
    }

    /// <summary>
    ///     Refills the list from the store, keeping the selected file when it still exists. The
    ///     built-in rules row is always the first item — also when the store listing cannot be read,
    ///     so the tab never loses the default context. The user file counter follows the store
    ///     listing, so the empty state can still be detected. A file that disappeared clears the
    ///     selection and the edited content.
    /// </summary>
    private void ReloadFiles()
    {
        var selectedName = SelectedFile?.FileName;

        Files.Clear();
        Files.Add(ProjectContextFileViewModel.CreateBuiltIn());
        UserFilesCount = 0;

        IReadOnlyList<ProjectContextFile> files;
        try
        {
            files = _store.ListFiles(DocumentKey);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось прочитать список файлов контекста");
            _notify.Error($"Не удалось прочитать файлы контекста: {exception.Message}");
            SelectedFile = null;
            return;
        }

        foreach (var file in files)
            Files.Add(new ProjectContextFileViewModel(file));
        UserFilesCount = files.Count;

        SelectedFile = selectedName is null
            ? null
            : Files.FirstOrDefault(
                file => string.Equals(file.FileName, selectedName, StringComparison.Ordinal));
    }

    private void ClearFiles()
    {
        SelectedFile = null;
        Files.Clear();
        UserFilesCount = 0;
        FileContent = string.Empty;
    }
}
