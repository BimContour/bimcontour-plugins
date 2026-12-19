using System.Collections.Generic;
using BimContour.Revit.Ui.Core.ElementFilter;
using BimContour.Revit.WallByFace.Core.Definitions;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     The labelled choices the «Контур стен» tab offers: the element source, the offset direction and
///     mode, and the operators of the filter rules. Values are the <c>int</c> of the core enums
///     persisted in the plugin settings, so an older settings file keeps loading when an enum gains
///     values.
/// </summary>
public static class ContourOptionCatalog
{
    /// <summary>
    ///     Where the walls are selected: the whole project or the active view, matched by the core
    ///     <see cref="SourceScope" /> value.
    /// </summary>
    public static IReadOnlyList<OptionItem> Sources { get; } = new[]
    {
        new OptionItem((int)SourceScope.Project, "Из проекта"),
        new OptionItem((int)SourceScope.ActiveView, "Из активного вида")
    };

    /// <summary>
    ///     The side the new contour goes to, matched by the core <see cref="OffsetDirection" /> value:
    ///     inside the source contour or outside it.
    /// </summary>
    public static IReadOnlyList<OptionItem> Directions { get; } = new[]
    {
        new OptionItem((int)OffsetDirection.Inside, "Внутрь контура"),
        new OptionItem((int)OffsetDirection.Outside, "Наружу контура")
    };

    /// <summary>
    ///     How the offset is measured, matched by the core <see cref="OffsetMode" /> value: the new wall
    ///     face is flush with the source wall face, or the source wall axis is offset by the distance.
    /// </summary>
    public static IReadOnlyList<OptionItem> Modes { get; } = new[]
    {
        new OptionItem((int)OffsetMode.Flush, "Встык к грани стены"),
        new OptionItem((int)OffsetMode.Centerline, "От оси стены")
    };

    /// <summary>
    ///     The rule operators offered by the filter table, matched by the core operator value. The
    ///     numeric comparisons of <see cref="ParameterRuleOperator" /> are not offered: the filter
    ///     selects walls by their names and codes, not by rounded numeric values.
    /// </summary>
    public static IReadOnlyList<OptionItem> Operators { get; } = new[]
    {
        new OptionItem((int)ParameterRuleOperator.Equals, "Равно"),
        new OptionItem((int)ParameterRuleOperator.NotEquals, "Не равно"),
        new OptionItem((int)ParameterRuleOperator.Contains, "Содержит"),
        new OptionItem((int)ParameterRuleOperator.NotContains, "Не содержит"),
        new OptionItem((int)ParameterRuleOperator.Exists, "Параметр есть")
    };
}
