using System.Globalization;
using System.Windows.Media;
using BimContour.Revit.LinkedElementFinder.Core.Results;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     One row of the «Результаты» table: an element id resolved in one source, with the localized
///     status and its color.
/// </summary>
public sealed class ResultRowViewModel : ObservableObject
{
    /// <summary>Creates the row from a search result.</summary>
    public ResultRowViewModel(LinkedSearchRow row)
    {
        Row = row;
    }

    /// <summary>The search result behind the row, used by the 3D commands.</summary>
    public LinkedSearchRow Row { get; }

    /// <summary>The element id inside its source document.</summary>
    public long ElementId => Row.ElementId;

    /// <summary>The element id as text, so the column filter sees a string.</summary>
    public string Id => Row.ElementId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The source the element was found in.</summary>
    public string SourceName => Row.SourceName;

    /// <summary>Whether the element was found in the current document.</summary>
    public bool IsHostDocument => Row.IsHostDocument;

    /// <summary>The raw lookup status.</summary>
    public LinkedElementStatus Status => Row.Status;

    /// <summary>The Russian status label.</summary>
    public string StatusLabel => LinkedElementStatusLabel.For(Row.Status);

    /// <summary>The status foreground, so the table row shows the outcome at a glance.</summary>
    public Brush StatusBrush => LinkedElementStatusLabel.BrushFor(Row.Status);

    /// <summary>The element name, when Revit reports one.</summary>
    public string ElementName => Row.ElementName ?? string.Empty;

    /// <summary>The category name, when Revit reports one.</summary>
    public string CategoryName => Row.CategoryName ?? string.Empty;

    /// <summary>The level name, when Revit reports one.</summary>
    public string LevelName => Row.LevelName ?? string.Empty;

    /// <summary>The element <c>UniqueId</c>.</summary>
    public string UniqueId => Row.UniqueId ?? string.Empty;

    /// <summary>The reason of a failed lookup, or a warning.</summary>
    public string Message => Row.Message ?? string.Empty;

    /// <summary>Whether the row carries a usable box for the 3D view.</summary>
    public bool HasBounds => Row.HasBounds;
}
