using System.Collections.ObjectModel;
using System.Collections.Specialized;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The editor half of the «Справочники» tab: the editable rows of the loaded code set, their
///     add/delete/save commands and the synchronization of the «Коды» tree with the edited rows.
/// </summary>
public sealed partial class CodesLibraryTabViewModel
{
    private bool _suppressEditorDirty;

    /// <summary>The rows of the set being edited, in the order of the grid.</summary>
    public ObservableCollection<CodeEntryRowViewModel> EditRows { get; } = new();

    [ObservableProperty] private CodeEntryRowViewModel? _selectedRow;
    [ObservableProperty] private int _rowCount;
    [ObservableProperty] private string _editorTitle = "Заготовка не загружена";

    /// <summary>Whether the editor differs from the last loaded or saved content.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>
    ///     Raised after «Добавить строку» created a row; the view scrolls to it and starts editing
    ///     its code cell. Loads and imports replace rows wholesale and do not raise it.
    /// </summary>
    public event Action<CodeEntryRowViewModel>? RowAddedForEdit;

    /// <summary>
    ///     Appends an empty row, selects it and focuses the grid. The row is edited in place; it
    ///     reaches the library only through «Сохранить в библиотеку».
    /// </summary>
    [RelayCommand]
    private void AddRow()
    {
        var row = new CodeEntryRowViewModel(string.Empty, string.Empty);
        row.PropertyChanged += OnRowPropertyChanged;
        EditRows.Add(row);
        SelectedRow = row;
        SetStatus("Новая строка добавлена: введите код и описание.", StatusMessageType.Info);
        RowAddedForEdit?.Invoke(row);
    }

    /// <summary>
    ///     Removes the selected row. The change stays in memory until the set is saved, so a wrong
    ///     deletion is undone by loading the set again.
    /// </summary>
    [RelayCommand]
    private void RemoveRows()
    {
        var row = SelectedRow;
        if (row is null)
        {
            SetStatus("Выберите строку для удаления.", StatusMessageType.Error);
            return;
        }

        EditRows.Remove(row);
        SetStatus($"Строка «{row.Code}» удалена. Сохраните заготовку, чтобы записать изменения.",
            StatusMessageType.Info);
    }

    /// <summary>
    ///     Validates the rows and saves them to the library. The saved content replaces the tree
    ///     source, so the «Коды» tab shows exactly what was written; codes that stay in the set
    ///     keep their checkmarks.
    /// </summary>
    [RelayCommand]
    private void SaveToLibrary()
    {
        if (EditRows.Count == 0)
        {
            SetStatus("Нет строк для сохранения: загрузите заготовку или добавьте строки.",
                StatusMessageType.Error);
            return;
        }

        if (!TryBuildEntries(out var entries)) return;

        // A set the tree builder rejects would save fine but open as an empty tree every time;
        // such a заготовка is refused while the rows are still on screen.
        if (!TryBuildTree(entries, out _)) return;

        var name = _input.Prompt("Сохранить заготовку", "Имя заготовки:", _loadedLibraryName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(name)) return;

        name = name!.Trim();
        if (_store.Exists(name)
            && !_input.Confirm($"Заготовка «{name}» уже существует. Перезаписать?", "Сохранить заготовку"))
            return;

        try
        {
            _store.Save(name, entries);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось сохранить заготовку «{Name}»", name);
            _notify.Error($"Не удалось сохранить заготовку «{name}»: {exception.Message}");
            return;
        }

        CommitSavedSet(name, entries);
    }

    /// <summary>
    ///     Adopts the saved content: the editor rows are normalized, the tree is rebuilt from the
    ///     written set and the checkmarks of the codes that stayed in the set are kept.
    /// </summary>
    private void CommitSavedSet(string name, IReadOnlyList<CodeEntry> entries)
    {
        _entries = entries;
        _loadedLibraryName = name;
        UpdateEditorTitle();
        SyncEditorRows();
        IsDirty = false;
        _treeStale = false;
        CodeCount = _entries.Count;
        PruneCheckedCodes();
        BuildTree();

        RefreshLibrary();
        SelectedLibraryName = LibraryNames.FirstOrDefault(
            existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase));
        SetStatus($"Заготовка «{name}» сохранена: {entries.Count} строк.", StatusMessageType.Info);
    }

    /// <summary>
    ///     Rebuilds the tree source from the edited rows when they changed since the last sync.
    ///     Returns whether the rows are valid; invalid rows leave the tree empty, report the
    ///     problem in the status bar and are retried after the next edit.
    /// </summary>
    internal bool TrySyncFromEditor()
    {
        if (!_treeStale) return true;
        if (!TryBuildEntries(out var entries)) return false;

        _entries = entries;
        _treeStale = false;
        CodeCount = _entries.Count;
        PruneCheckedCodes();
        return BuildTree();
    }

    /// <summary>
    ///     Rebuilds the editor rows from the entry list, without marking the editor dirty. Called
    ///     when the entries are replaced wholesale (load, import, save).
    /// </summary>
    private void SyncEditorRows()
    {
        _suppressEditorDirty = true;
        try
        {
            EditRows.Clear();
            foreach (var entry in _entries)
            {
                var row = new CodeEntryRowViewModel(entry);
                row.PropertyChanged += OnRowPropertyChanged;
                EditRows.Add(row);
            }

            RowCount = EditRows.Count;
            SelectedRow = EditRows.FirstOrDefault();
        }
        finally
        {
            _suppressEditorDirty = false;
        }
    }

    private void OnRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_suppressEditorDirty) return;
        MarkEditorChanged();
    }

    /// <summary>
    ///     Marks the editor as changed: the tree source is stale and the content differs from what
    ///     the library holds until it is saved.
    /// </summary>
    private void MarkEditorChanged()
    {
        _treeStale = true;
        IsDirty = true;
    }

    /// <summary>Keeps the row count current and marks the editor on add/remove.</summary>
    private void OnEditRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RowCount = EditRows.Count;
        if (!_suppressEditorDirty) MarkEditorChanged();
    }

    /// <summary>
    ///     Validates the edited rows: every row needs a non-empty trimmed code, and codes must be
    ///     unique. On failure the status bar explains the problem and the editor keeps its rows.
    /// </summary>
    private bool TryBuildEntries(out List<CodeEntry> entries)
    {
        entries = new List<CodeEntry>(EditRows.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in EditRows)
        {
            var code = row.Code.Trim();
            if (code.Length == 0)
            {
                SetStatus("Строка без кода: заполните код или удалите строку.", StatusMessageType.Error);
                entries.Clear();
                return false;
            }

            if (!seen.Add(code))
            {
                SetStatus($"Код «{code}» повторяется: оставьте одну строку.", StatusMessageType.Error);
                entries.Clear();
                return false;
            }

            entries.Add(row.ToEntry());
        }

        return true;
    }

    /// <summary>
    ///     Asks before replacing the editor with new content while it holds unsaved changes.
    ///     Returns whether the replacement may proceed.
    /// </summary>
    private bool GuardUnsavedEdits()
    {
        if (!IsDirty) return true;

        return _input.Confirm(
            "В редакторе есть несохранённые изменения. Загрузить другое содержимое и потерять их?",
            "Несохранённые изменения");
    }

    private void UpdateEditorTitle()
        => EditorTitle = _loadedLibraryName ?? "Новая заготовка";
}
