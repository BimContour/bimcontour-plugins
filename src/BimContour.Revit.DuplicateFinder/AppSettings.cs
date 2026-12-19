using System.Collections.Generic;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.DuplicateFinder;

/// <summary>
///     User settings of «Поиск дублей». <see cref="UiSettings" /> already provides the window size and
///     the column widths; the check parameters are added here and persisted as <c>settings.json</c> in
///     the plugin's data folder.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>
    ///     The geometry tolerance in millimetres: the largest centre offset and size difference at
    ///     which two elements still count as duplicates.
    /// </summary>
    public double ToleranceMm { get; set; } = DuplicateFinderConstants.DefaultToleranceMm;

    /// <summary>
    ///     When <see langword="true" />, a pair whose elements both report a host is only compared when
    ///     both elements belong to the same host (the wall of a door, the level of a beam).
    /// </summary>
    public bool SameHostWallOnly { get; set; } = true;

    /// <summary>
    ///     The classification code parameter (type parameter of the element, read from the instance as
    ///     a fallback). The quantity schedules are built by this parameter, so a shared nested component
    ///     with the parent's code is a duplicate schedule record.
    /// </summary>
    public string CodeParameterName { get; set; } = DuplicateFinderConstants.DefaultCodeParameterName;

    /// <summary>
    ///     When <see langword="true" />, a shared nested component carrying the same classification code
    ///     as its parent is reported as a duplicate (the parent is the primary element).
    /// </summary>
    public bool DetectNestedByCode { get; set; } = true;

    /// <summary>
    ///     When <see langword="true" />, a duplicate group prefers the element whose classification code
    ///     is filled as its primary element (among the readable ids); nested groups still keep the
    ///     parent. When <see langword="false" />, the primary is the smallest readable id.
    /// </summary>
    public bool PreferFilledCodeAsPrimary { get; set; } = DuplicateFinderConstants.DefaultPreferFilledCodeAsPrimary;

    /// <summary>
    ///     Classification codes that never make a nested pair a duplicate, separated by commas/semicolons:
    ///     the project's placeholders such as «999» («не классифицировано») are not part of the quantity
    ///     schedules. Affects the nested-code rule only.
    /// </summary>
    public string ExcludedCodes { get; set; } = DuplicateFinderConstants.DefaultExcludedCodes;

    /// <summary>
    ///     The model categories to check, as portable <c>BuiltInCategory</c> names (such as
    ///     <c>OST_Doors</c>). <see langword="null" /> means the user has not chosen yet: the window
    ///     ticks the recommended categories (model categories with material quantities, except the
    ///     service ones). An empty list is an explicit «nothing selected».
    /// </summary>
    public List<string>? CheckCategories { get; set; }
}
