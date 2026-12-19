using System.Linq;
using BimContour.Revit.ElementLength.Core.Sections;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.ElementLength.ViewModels;

/// <summary>
///     The «Объединить группы» action over the selected rows.
/// </summary>
public sealed partial class GroupsTabViewModel
{
    /// <summary>
    ///     Merges the selected rows into one group, so near-identical sections the user has verified
    ///     in 3D share a single assigned mass. The merged key is recomputed from the combined
    ///     averages. A merge whose key matches a remaining group flows into that group instead of
    ///     adding a duplicate row — the key is the stored identity of the assigned mass, and a
    ///     duplicate would let the last-saved value win.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanMerge))]
    private void MergeGroups()
    {
        if (_selectedRows.Count < 2) return;

        var selectedCount = _selectedRows.Count;
        var merged = SectionGrouper.Merge(_selectedRows.Select(row => row.Group).ToList());
        var mergedRow = CreateRow(merged, null);
        var replacement = Groups.Where(row => !_selectedRows.Contains(row)).ToList();

        var existing = replacement.FirstOrDefault(row => row.Group.Key.Equals(merged.Key));
        if (existing is not null)
        {
            var index = replacement.IndexOf(existing);
            replacement[index] = CreateRow(existing.Group.MergeWith(merged), null);
        }
        else
        {
            var position = Groups.IndexOf(_selectedRows[0]);
            if (position >= 0 && position <= replacement.Count)
                replacement.Insert(position, mergedRow);
            else
                replacement.Add(mergedRow);
        }

        ClearSelection();
        Groups.ReplaceAll(replacement);
        RefreshTotal();
        RefreshHealth();
        SetStatus($"Объединено групп: {selectedCount} → 1, элементов: {merged.Count}.", StatusMessageType.Info);
    }

    private bool CanMerge() => HasSelection && _selectedRows.Count >= 2;
}
