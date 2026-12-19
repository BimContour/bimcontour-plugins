using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The selection half of the «Справочники» library list: the multi-row selection synced from
///     the view and the delete/rename commands over it. «Удалить» removes every selected set;
///     «Переименовать» works on a single selection.
/// </summary>
public sealed partial class CodesLibraryTabViewModel
{
    private IReadOnlyList<string> _selectedLibraryRows = Array.Empty<string>();

    /// <summary>
    ///     Remembers the rows currently selected in the library list. Called by the view on every
    ///     selection change; «Переименовать» re-evaluates its availability from the count.
    /// </summary>
    public void SetSelectedLibraryRows(IReadOnlyList<string> names)
    {
        _selectedLibraryRows = names;
        RenameCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void Delete()
    {
        // The view syncs the multi-row selection of the list; a stale or empty selection falls
        // back to the single selected name.
        var names = _selectedLibraryRows.Count > 0
            ? _selectedLibraryRows
            : SelectedLibraryName is { } single
                ? new[] { single }
                : Array.Empty<string>();

        if (names.Count == 0)
        {
            SetStatus("Выберите заготовки для удаления.", StatusMessageType.Error);
            return;
        }

        var prompt = names.Count == 1
            ? $"Удалить заготовку «{names[0]}»?"
            : $"Удалить {names.Count} заготовок: {string.Join(", ", names)}?";
        if (!_input.Confirm(prompt, "Удалить заготовки")) return;

        // One missing file must not stop the rest of the selection; failures are collected into a
        // single notification instead of a modal dialog per name.
        var deleted = new List<string>(names.Count);
        var failed = new List<string>();
        foreach (var name in names)
        {
            try
            {
                _store.Delete(name);
                deleted.Add(name);
            }
            catch (Exception exception)
            {
                failed.Add(name);
                _logger.LogWarning(exception, "Не удалось удалить заготовку «{Name}»", name);
            }
        }

        if (failed.Count > 0)
            _notify.Error($"Не удалось удалить заготовки: {string.Join(", ", failed)}.");

        // The editor keeps the rows of a deleted set that is loaded: they are no longer backed by
        // a library file, so the user may re-save them under the same or a new name. Only files
        // actually removed count — a failed delete leaves the set in place.
        var wasLoaded = deleted.Any(name =>
            string.Equals(_loadedLibraryName, name, StringComparison.OrdinalIgnoreCase));
        if (wasLoaded)
        {
            _loadedLibraryName = null;
            IsDirty = true;
            UpdateEditorTitle();
        }

        RefreshLibrary();

        var status = wasLoaded
            ? $"Удалено заготовок: {deleted.Count}. Строки остались в редакторе — сохраните их при необходимости."
            : $"Удалено заготовок: {deleted.Count}.";
        if (failed.Count > 0) status += $" Не удалось: {failed.Count}.";
        SetStatus(status, deleted.Count == 0 ? StatusMessageType.Error : StatusMessageType.Info);
    }

    [RelayCommand(CanExecute = nameof(CanRename))]
    private void Rename()
    {
        var name = SelectedLibraryName;
        if (string.IsNullOrWhiteSpace(name))
        {
            SetStatus("Выберите заготовку для переименования.", StatusMessageType.Error);
            return;
        }

        var newName = _input.Prompt("Переименовать заготовку", "Новое имя:", name!);
        if (string.IsNullOrWhiteSpace(newName)) return;

        newName = newName!.Trim();
        if (string.Equals(newName, name, StringComparison.Ordinal)) return;

        // Windows treats file names case-insensitively: a case-only change is not a rename, and
        // «уже существует» would be misleading for the very file being renamed.
        if (string.Equals(newName, name, StringComparison.OrdinalIgnoreCase))
        {
            SetStatus(
                "Имя отличается только регистром — на этой системе имя файла не изменится.",
                StatusMessageType.Info);
            return;
        }

        if (_store.Exists(newName))
        {
            SetStatus($"Заготовка «{newName}» уже существует.", StatusMessageType.Error);
            return;
        }

        try
        {
            _store.Rename(name!, newName);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось переименовать заготовку «{Name}»", name);
            _notify.Error($"Не удалось переименовать заготовку «{name}»: {exception.Message}");
            return;
        }

        // The loaded set follows the rename: the editor title and the proposed save name show the
        // new name. The name is taken from the refreshed listing, so a sanitized file name
        // («Новое/Имя» → «Новое%2FИмя») keeps matching later deletes and selections.
        var wasLoaded = string.Equals(_loadedLibraryName, name, StringComparison.OrdinalIgnoreCase);

        RefreshLibrary();
        var listedName = LibraryNames.FirstOrDefault(
            existing => string.Equals(existing, newName, StringComparison.OrdinalIgnoreCase)) ?? newName;
        SelectedLibraryName = listedName;
        if (wasLoaded)
        {
            _loadedLibraryName = listedName;
            UpdateEditorTitle();
        }

        SetStatus($"Заготовка «{name}» переименована в «{listedName}».", StatusMessageType.Info);
    }

    private bool CanRename() => _selectedLibraryRows.Count <= 1;
}
