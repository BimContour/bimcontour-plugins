using System.Collections.Generic;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.LinkedElementFinder;

/// <summary>
///     User settings of «Поиск в связях». <see cref="UiSettings" /> already provides the window size
///     and the column widths; the search state and the 3D view behaviour are added here and persisted
///     as <c>settings.json</c> in the plugin's data folder.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>The source keys selected in the previous session (the «Поиск» tab restores them).</summary>
    public List<string> SelectedSourceKeys { get; set; } = new();

    /// <summary>The id list typed in the previous session.</summary>
    public string LastIds { get; set; } = string.Empty;

    /// <summary>The base name of the 3D view the search results are shown in.</summary>
    public string ViewName { get; set; } = "Поиск в связях";

    /// <summary>
    ///     When <see langword="true" />, every element gets its own 3D view
    ///     (<c>«Поиск в связях» — «Связь» — ID 123</c>); otherwise one shared view is reused and its
    ///     section box follows the last search.
    /// </summary>
    public bool OneViewPerElement { get; set; }

    /// <summary>The section box padding around the element, in millimetres.</summary>
    public double SectionBoxPaddingMm { get; set; } = 500;

    /// <summary>The minimum section box size per axis, in millimetres (protects point-like elements).</summary>
    public double MinimumSectionExtentMm { get; set; } = 200;

    /// <summary>Whether the links that do not contain the found element are hidden in the search view.</summary>
    public bool HideOtherLinks { get; set; } = true;

    /// <summary>Whether the categories other than the found element's are hidden in the search view.</summary>
    public bool IsolateCategory { get; set; }

    /// <summary>Whether the 3D view is activated and zoomed after a successful search.</summary>
    public bool OpenViewAfterSearch { get; set; } = true;

    /// <summary>Whether the «Текущий документ» source is selected by default in a new session.</summary>
    public bool IncludeHostDocumentByDefault { get; set; }
}
