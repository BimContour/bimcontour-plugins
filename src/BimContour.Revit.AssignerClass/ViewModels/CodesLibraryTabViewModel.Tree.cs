using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Tree;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The tree half of the «Коды» tab: the flat entry set the tree is built from, the working-set
///     checkboxes and the search filter.
/// </summary>
public sealed partial class CodesLibraryTabViewModel
{
    private readonly HashSet<string> _checkedCodes = new(StringComparer.Ordinal);

    private IReadOnlyList<CodeEntry> _entries = Array.Empty<CodeEntry>();
    private int _selectableCount;
    private string? _loadedLibraryName;

    /// <summary>Whether the editor rows changed since the tree source was last built from them.</summary>
    private bool _treeStale;

    /// <summary>
    ///     Replaces the tree source and the editor rows with the given entries, dropping duplicates
    ///     that would make the tree builder reject the set. Returns whether the set builds into a
    ///     tree; on failure the rows stay in the editor and the reason is in the status bar.
    /// </summary>
    private bool SetEntries(IReadOnlyList<CodeEntry> entries, string? libraryName)
    {
        var unique = new List<CodeEntry>(entries.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in entries)
        {
            if (seen.Add(entry.Code)) unique.Add(entry);
        }

        _entries = unique;
        _checkedCodes.Clear();
        _loadedLibraryName = libraryName;
        _treeStale = false;
        IsDirty = false;
        CodeCount = unique.Count;
        SelectedCount = 0;
        SyncEditorRows();
        UpdateEditorTitle();
        return BuildTree();
    }

    /// <summary>
    ///     Rebuilds the tree from <see cref="_entries" />. Returns whether the set is tree-valid;
    ///     an invalid set (empty code segment, duplicated prefix) leaves the tree empty and the
    ///     reason in the status bar.
    /// </summary>
    private bool BuildTree()
    {
        Roots.Clear();
        _selectableCount = 0;
        if (_entries.Count == 0) return true;

        if (!TryBuildTree(_entries, out var tree)) return false;

        foreach (var root in tree.Roots)
            Roots.Add(CreateNode(root));

        _selectableCount = SelectableNodes().Count();
        ApplyFilter();
        UpdateSelectAllText();
        return true;
    }

    /// <summary>Validates the set against the tree builder and reports the failure.</summary>
    private bool TryBuildTree(IReadOnlyList<CodeEntry> entries, out ClassifierTree tree)
    {
        try
        {
            tree = CodeTreeBuilder.Build(entries, _uniformat);
            return true;
        }
        catch (FormatException exception)
        {
            tree = null!;
            _logger.LogWarning(exception, "Некорректный набор кодов");
            SetStatus($"Ошибка набора кодов: {exception.Message}", StatusMessageType.Error);
            return false;
        }
    }

    /// <summary>
    ///     Checks every selectable node when at least one is unchecked and unchecks every node when
    ///     the whole tree is checked; per-node change notifications keep the working set in sync.
    /// </summary>
    [RelayCommand]
    private void ToggleSelectAll()
    {
        var selectable = SelectableNodes().ToList();
        if (selectable.Count == 0)
        {
            SetStatus("В дереве нет кодов для отметки.", StatusMessageType.Error);
            return;
        }

        var select = selectable.Any(node => !node.IsChecked);
        foreach (var node in selectable)
            node.IsChecked = select;

        SetStatus(
            select ? $"Отмечены все коды: {selectable.Count}." : "Все отметки сняты.",
            StatusMessageType.Info);
    }

    private IEnumerable<CodeTreeNodeViewModel> SelectableNodes()
        => Roots.SelectMany(EnumerateSelfAndDescendants).Where(node => node.IsSelectable);

    private static IEnumerable<CodeTreeNodeViewModel> EnumerateSelfAndDescendants(CodeTreeNodeViewModel node)
    {
        yield return node;
        foreach (var descendant in node.Children.SelectMany(EnumerateSelfAndDescendants))
            yield return descendant;
    }

    private void UpdateSelectAllText()
        => SelectAllText = _selectableCount > 0 && SelectedCount == _selectableCount
            ? "Снять все"
            : "Отметить все";

    private CodeTreeNodeViewModel CreateNode(CodeNode node)
    {
        var viewModel = new CodeTreeNodeViewModel(node);

        foreach (var child in node.Children)
            viewModel.Children.Add(CreateNode(child));

        viewModel.IsChecked = viewModel.IsSelectable && _checkedCodes.Contains(viewModel.Code);
        viewModel.CheckedChanged += OnNodeCheckedChanged;
        return viewModel;
    }

    private void OnNodeCheckedChanged(object? sender, EventArgs e)
    {
        if (sender is not CodeTreeNodeViewModel { IsSelectable: true } node) return;

        if (node.IsChecked) _checkedCodes.Add(node.Code);
        else _checkedCodes.Remove(node.Code);

        SelectedCount = _checkedCodes.Count;
    }

    private void ApplyFilter()
    {
        var filter = (SearchText ?? string.Empty).Trim();
        foreach (var root in Roots)
            ApplyFilter(root, filter);
    }

    /// <summary>
    ///     Shows a node when it matches the filter itself (then its whole subtree is shown) or when
    ///     at least one descendant matches.
    /// </summary>
    private static bool ApplyFilter(CodeTreeNodeViewModel node, string filter)
    {
        if (node.Contains(filter))
        {
            SetVisible(node, true);
            return true;
        }

        var visible = false;
        foreach (var child in node.Children)
            visible |= ApplyFilter(child, filter);

        node.IsVisible = visible;
        return visible;
    }

    private static void SetVisible(CodeTreeNodeViewModel node, bool visible)
    {
        node.IsVisible = visible;
        foreach (var child in node.Children)
            SetVisible(child, visible);
    }

    private void ClearTree()
    {
        _entries = Array.Empty<CodeEntry>();
        _checkedCodes.Clear();
        Roots.Clear();
        _loadedLibraryName = null;
        _selectableCount = 0;
        _treeStale = false;
        IsDirty = false;
        CodeCount = 0;
        SelectedCount = 0;
        SyncEditorRows();
        UpdateEditorTitle();
    }

    /// <summary>Drops the checked codes that no longer exist in the entry set.</summary>
    private void PruneCheckedCodes()
    {
        var present = new HashSet<string>(_entries.Select(entry => entry.Code), StringComparer.Ordinal);
        _checkedCodes.RemoveWhere(code => !present.Contains(code));
        SelectedCount = _checkedCodes.Count;
    }
}
