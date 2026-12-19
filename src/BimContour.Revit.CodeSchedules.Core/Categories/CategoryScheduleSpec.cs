using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.Categories;

/// <summary>
///     The definition of one category schedule built from the classifier table: the category the schedule
///     is created for, the parameters its rows mark with checkboxes and the classifier codes the
///     table stores for the category.
/// </summary>
public sealed class CategoryScheduleSpec
{
    /// <summary>
    ///     Creates the spec.
    /// </summary>
    /// <param name="name">The schedule name: the category name sanitized for Revit.</param>
    /// <param name="categoryName">The «Категория Revit» cell the table stores.</param>
    /// <param name="rowCount">The number of table rows of the category.</param>
    /// <param name="codeCount">The number of unique classifier codes of the category.</param>
    /// <param name="fieldNames">
    ///     The union of the checked parameters of the category rows, in first-appearance order.
    /// </param>
    public CategoryScheduleSpec(
        string name,
        string categoryName,
        int rowCount,
        int codeCount,
        IReadOnlyList<string> fieldNames)
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        if (categoryName is null) throw new ArgumentNullException(nameof(categoryName));
        if (fieldNames is null) throw new ArgumentNullException(nameof(fieldNames));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("The schedule name must not be empty.", nameof(name));
        if (string.IsNullOrWhiteSpace(categoryName))
            throw new ArgumentException("The Revit category must not be empty.", nameof(categoryName));
        if (rowCount < 0) throw new ArgumentOutOfRangeException(nameof(rowCount));
        if (codeCount < 0) throw new ArgumentOutOfRangeException(nameof(codeCount));

        Name = name;
        CategoryName = categoryName.Trim();
        RowCount = rowCount;
        CodeCount = codeCount;
        FieldNames = fieldNames.ToList();
    }

    /// <summary>
    ///     The schedule name: the category name sanitized for Revit.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     The «Категория Revit» name the schedule's category resolves from.
    /// </summary>
    public string CategoryName { get; }

    /// <summary>
    ///     The number of classifier table rows of the category: a category can occupy several codes and
    ///     several level rows.
    /// </summary>
    public int RowCount { get; }

    /// <summary>
    ///     The number of unique classifier codes the category's rows carry. The rooms block has no
    ///     codes, so a category of the block has zero.
    /// </summary>
    public int CodeCount { get; }

    /// <summary>
    ///     The checked parameter names of all category rows merged, in first-appearance order.
    /// </summary>
    public IReadOnlyList<string> FieldNames { get; }
}
