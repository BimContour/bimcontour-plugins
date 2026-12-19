using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.CheckViews;

/// <summary>
///     One check view of the run: a 3D view per classifier code, filtered to the elements that carry
///     the code, or — when <see cref="ValueFilter" /> is set — to the elements that carry the code
///     and one paired parameter value of the code. The properties are plain strings and lists, so
///     the spec crosses the Core/Revit boundary.
/// </summary>
public sealed class CheckViewSpec
{
    /// <summary>
    ///     Creates the spec.
    /// </summary>
    /// <param name="key">
    ///     The row key, unique within the batch: the classifier code, or — for a value view — the
    ///     code, the parameter and the value, so two values of one code never share a key.
    /// </param>
    /// <param name="code">The classifier code the view's filter matches.</param>
    /// <param name="description">The classifier description the code belongs to.</param>
    /// <param name="categoryNames">The Revit category names of the position rows.</param>
    /// <param name="viewName">The check view name, already sanitized.</param>
    /// <param name="templateName">The check view template name, already sanitized.</param>
    /// <param name="valueFilter">
    ///     The paired parameter value the view additionally filters by, or <see langword="null" />
    ///     for the code's plain check view.
    /// </param>
    public CheckViewSpec(
        string key,
        string code,
        string description,
        IReadOnlyList<string> categoryNames,
        string viewName,
        string templateName,
        CheckViewValueFilter? valueFilter = null)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("The check view key must not be empty.", nameof(key));
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("The check view code must not be empty.", nameof(code));
        if (categoryNames is null)
            throw new ArgumentNullException(nameof(categoryNames));

        Key = key;
        Code = code;
        Description = description ?? string.Empty;
        CategoryNames = categoryNames.ToList();
        ViewName = viewName ?? string.Empty;
        TemplateName = templateName ?? string.Empty;
        ValueFilter = valueFilter;
    }

    /// <summary>
    ///     The row key, unique within the batch: the classifier code for a plain code view, or the
    ///     code, the parameter and the value for a value view.
    /// </summary>
    public string Key { get; }

    /// <summary>
    ///     The classifier code the view's filter matches.
    /// </summary>
    public string Code { get; }

    /// <summary>
    ///     The classifier description of the code.
    /// </summary>
    public string Description { get; }

    /// <summary>
    ///     The Revit category names of the position rows, in first-appearance order.
    /// </summary>
    public IReadOnlyList<string> CategoryNames { get; }

    /// <summary>
    ///     The check view name, e.g. «05.01.02 Форшахта».
    /// </summary>
    public string ViewName { get; }

    /// <summary>
    ///     The check view template name, e.g. «Шаблон 05.01.02 Форшахта».
    /// </summary>
    public string TemplateName { get; }

    /// <summary>
    ///     The paired parameter value the view additionally filters by, or <see langword="null" />
    ///     for the code's plain check view.
    /// </summary>
    public CheckViewValueFilter? ValueFilter { get; }
}
