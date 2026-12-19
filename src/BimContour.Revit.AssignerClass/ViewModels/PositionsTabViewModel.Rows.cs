using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The table half of the «Позиции» tab: the conversion of the working-set positions into
///     editable rows. A row survives a refresh while its code is still in the working set, so the
///     user's descriptions are not lost.
/// </summary>
public sealed partial class PositionsTabViewModel
{
    private void SetRowsFromWorkingSet(bool preserveExisting)
    {
        var existing = preserveExisting
            ? IndexByCode(Positions)
            : new Dictionary<string, PositionRowViewModel>(StringComparer.Ordinal);

        ReplaceRows(BuildRows(_workingSet.Positions, existing));
    }

    private static Dictionary<string, PositionRowViewModel> IndexByCode(IEnumerable<PositionRowViewModel> rows)
    {
        var index = new Dictionary<string, PositionRowViewModel>(StringComparer.Ordinal);

        // Assignment, not Add: a hand-edited library file may repeat a code, and the tab must not
        // crash on it.
        foreach (var row in rows)
            index[row.Code] = row;

        return index;
    }

    private void SetRowsFromPositions(IReadOnlyList<ClassifierPosition> positions)
    {
        ReplaceRows(BuildRows(
            positions,
            new Dictionary<string, PositionRowViewModel>(StringComparer.Ordinal)));
    }

    /// <summary>Builds rows from the positions. A row whose code already exists is reused as is.</summary>
    private static List<PositionRowViewModel> BuildRows(
        IReadOnlyList<ClassifierPosition> positions,
        IReadOnlyDictionary<string, PositionRowViewModel> existing)
    {
        var rows = new List<PositionRowViewModel>(positions.Count);

        foreach (var position in positions)
        {
            if (existing.TryGetValue(position.Code, out var row))
            {
                rows.Add(row);
                continue;
            }

            rows.Add(new PositionRowViewModel(position));
        }

        return rows;
    }

    private void ReplaceRows(IReadOnlyList<PositionRowViewModel> rows)
    {
        var selectedCode = SelectedPosition?.Code;

        Positions.Clear();
        foreach (var row in rows)
            Positions.Add(row);

        PositionCount = Positions.Count;
        SelectedPosition = selectedCode is null
            ? Positions.FirstOrDefault()
            : Positions.FirstOrDefault(row => row.Code == selectedCode) ?? Positions.FirstOrDefault();
    }
}
