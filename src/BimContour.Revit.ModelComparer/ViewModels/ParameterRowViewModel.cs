using System.Windows.Media;
using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Core.Parameters;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     One row of the «Параметры» table: a matched pair whose classification code is equal in both
///     models, or an element of the code that exists in one model only. The row shows the static
///     fields of the element (category, name, family, type, level), the compared required parameters
///     and the localized status: «Есть изменения (N)» / «Без изменений» for a pair,
///     «Только в старой» / «Только в новой» for an element without a pair.
/// </summary>
public sealed class ParameterRowViewModel
{
    private static readonly Brush ChangedBrush = CreateBrush(0xEF, 0x6C, 0x00);
    private static readonly Brush UnchangedBrush = CreateBrush(0x2E, 0x7D, 0x32);
    private static readonly Brush OnlyInOriginalBrush = CreateBrush(0xC6, 0x28, 0x28);

    /// <summary>Creates the row of one compared pair or of one element with a single side.</summary>
    /// <param name="row">The compared required parameters of the pair or of the one-sided element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="row" /> is <see langword="null" />.</exception>
    public ParameterRowViewModel(ParameterComparisonRow row)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));

        var oneSidedSide = Row.IsOnlyInOriginal ? ComparisonModelSide.Original
            : Row.IsOnlyInModified ? ComparisonModelSide.Modified
            : (ComparisonModelSide?)null;

        var cells = new List<ParameterCellViewModel>(row.Values.Count);
        foreach (var value in row.Values) cells.Add(new ParameterCellViewModel(value, oneSidedSide));
        Cells = cells;
    }

    /// <summary>The compared required parameters of the pair or of the one-sided element.</summary>
    public ParameterComparisonRow Row { get; }

    /// <summary>The matched pair behind the row; <see langword="null" /> for a one-sided element.</summary>
    public MatchedElementPair? Pair => Row.Pair;

    /// <summary>The element name.</summary>
    public string Name => Row.DisplayElement.Name;

    /// <summary>The category name; an empty name is shown as «(без категории)».</summary>
    public string CategoryName =>
        string.IsNullOrWhiteSpace(Row.DisplayElement.CategoryName)
            ? ResultRowViewModel.NoCategoryLabel
            : Row.DisplayElement.CategoryName;

    /// <summary>The family name; empty for an element without a family.</summary>
    public string FamilyName => Row.DisplayElement.FamilyName;

    /// <summary>The type (symbol) name.</summary>
    public string TypeName => Row.DisplayElement.TypeName;

    /// <summary>The level name.</summary>
    public string LevelName => Row.DisplayElement.LevelName;

    /// <summary>
    ///     «Есть изменения (N)» when any required parameter differs, otherwise «Без изменений»; for an
    ///     element that exists in one model only — «Только в старой» or «Только в новой».
    /// </summary>
    public string StatusLabel => Row.IsOnlyInOriginal ? "Только в старой"
        : Row.IsOnlyInModified ? "Только в новой"
        : Row.HasChanges ? $"Есть изменения ({Row.ChangedCount})"
        : "Без изменений";

    /// <summary>The status foreground, so a row with differences or a one-sided element stands out.</summary>
    public Brush StatusBrush => Row.IsOnlyInOriginal ? OnlyInOriginalBrush
        : Row.IsOnlyInModified ? UnchangedBrush
        : Row.HasChanges ? ChangedBrush
        : UnchangedBrush;

    /// <summary>The compared parameters in the order of the table's dynamic columns.</summary>
    public IReadOnlyList<ParameterCellViewModel> Cells { get; }

    /// <summary>The element id in the old model; <c>0</c> when the element exists in the new model only.</summary>
    public long OriginalElementId => Row.OriginalElementId;

    /// <summary>The element id in the new model; <c>0</c> when the element exists in the old model only.</summary>
    public long ModifiedElementId => Row.ModifiedElementId;

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
