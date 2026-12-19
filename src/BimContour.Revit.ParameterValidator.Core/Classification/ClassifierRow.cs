using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ParameterValidator.Core.Classification;

/// <summary>
///     One position row of the classifier table: a classifier code with its Revit category, description and
///     the parameter checkboxes that define the schedule fields.
/// </summary>
public sealed class ClassifierRow
{
    /// <summary>
    ///     Creates the row.
    /// </summary>
    /// <param name="level">The «Уровень» cell, «ПЧ» or «НЧ». Informational only.</param>
    /// <param name="costItem">The «Статья затрат BIM» cell.</param>
    /// <param name="categoryName">The «Категория Revit» cell.</param>
    /// <param name="code">
    ///     The «Код по классификатору» cell, or <see langword="null" /> when the cell is not a text
    ///     code (e.g. the rooms block stores a checkbox there).
    /// </param>
    /// <param name="description">The «Описание по классификатору» cell.</param>
    /// <param name="fields">The parameter columns with their checkboxes and paired values.</param>
    public ClassifierRow(
        string level,
        string costItem,
        string categoryName,
        string? code,
        string description,
        IReadOnlyList<ClassifierFieldState> fields)
    {
        if (string.IsNullOrWhiteSpace(categoryName))
            throw new ArgumentException("The Revit category must not be empty.", nameof(categoryName));
        if (fields is null)
            throw new ArgumentNullException(nameof(fields));

        Level = level?.Trim() ?? string.Empty;
        CostItem = costItem?.Trim() ?? string.Empty;
        CategoryName = categoryName!.Trim();
        Code = string.IsNullOrWhiteSpace(code) ? null : code!.Trim();
        Description = description?.Trim() ?? string.Empty;
        Fields = fields.ToList();
    }

    /// <summary>
    ///     The «Уровень» cell («ПЧ»/«НЧ»). Informational: the level does not affect the schedule.
    /// </summary>
    public string Level { get; }

    /// <summary>
    ///     The «Статья затрат BIM» cell.
    /// </summary>
    public string CostItem { get; }

    /// <summary>
    ///     The «Категория Revit» cell, e.g. «Стены».
    /// </summary>
    public string CategoryName { get; }

    /// <summary>
    ///     The «Код по классификатору» cell, or <see langword="null" /> when the cell holds a
    ///     checkbox instead of a code.
    /// </summary>
    public string? Code { get; }

    /// <summary>
    ///     The «Описание по классификатору» cell.
    /// </summary>
    public string Description { get; }

    /// <summary>
    ///     The parameter columns of the row: name, checkbox and paired value for each.
    /// </summary>
    public IReadOnlyList<ClassifierFieldState> Fields { get; }
}
