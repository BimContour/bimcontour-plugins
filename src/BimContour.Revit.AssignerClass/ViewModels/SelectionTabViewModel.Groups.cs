using System.Collections.Generic;
using System.Windows.Data;
using CommunityToolkit.Mvvm.Input;
using StatusMessageTypeKind = BimContour.Revit.Ui.ViewModels.StatusMessageType;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The grouping commands of the «Выбор» tab and the group header checkboxes. The grouping is
///     kept across a repeated collection, so a new snapshot appears under the same groups; the group
///     checkboxes apply to the rows of their group only.
/// </summary>
public sealed partial class SelectionTabViewModel
{
    /// <summary>
    ///     The largest table that can be grouped. Regrouping a six-digit row count through
    ///     <see cref="ListCollectionView" /> allocates heavily and regenerates every group
    ///     container of the virtualized grid; under that memory pressure the next view activation
    ///     took Revit down natively.
    /// </summary>
    private const int MaxGroupingRows = 50_000;

    /// <summary>
    ///     Groups the table by the property behind the clicked column; the column header context
    ///     menu passes the column's sort member path.
    /// </summary>
    [RelayCommand]
    private void GroupBy(string? propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName)) return;

        if (AllRows.Count > MaxGroupingRows)
        {
            SetStatus(
                $"Группировка недоступна: в таблице {AllRows.Count} элементов (лимит {MaxGroupingRows}).",
                StatusMessageTypeKind.Error);
            return;
        }

        Rows.GroupDescriptions.Clear();
        Rows.GroupDescriptions.Add(new PropertyGroupDescription(propertyName));
    }

    /// <summary>Removes the grouping; the table returns to a flat list.</summary>
    [RelayCommand]
    private void Ungroup() => Rows.GroupDescriptions.Clear();

    /// <summary>
    ///     Applies a group header checkbox to every row in the group as one batch. Groups can nest
    ///     when the table is grouped by more than one column, so nested groups are walked
    ///     recursively.
    /// </summary>
    public void SetGroupSelection(CollectionViewGroup? group, bool isSelected)
    {
        if (group is null) return;

        var rows = new List<SelectionRowViewModel>();
        CollectGroupRows(group, rows);
        _selectAll.ApplyTo(rows, isSelected);
    }

    private static void CollectGroupRows(CollectionViewGroup group, List<SelectionRowViewModel> rows)
    {
        foreach (var item in group.Items)
        {
            switch (item)
            {
                case SelectionRowViewModel row:
                    rows.Add(row);
                    break;
                case CollectionViewGroup nested:
                    CollectGroupRows(nested, rows);
                    break;
            }
        }
    }
}
