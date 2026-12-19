using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.Schedules;

/// <summary>
///     The definition of one schedule built from the classifier table: a unique name, the classifier code
///     the schedule is filtered by, the Revit categories it spans and the parameter fields it shows.
/// </summary>
public sealed class ScheduleSpec
{
    /// <summary>
    ///     Creates the spec.
    /// </summary>
    /// <param name="name">The schedule name, already sanitized and unique within the batch.</param>
    /// <param name="code">
    ///     The classifier code the schedule filters elements by, or <see langword="null" /> when the
    ///     position has no code and the schedule shows the whole categories.
    /// </param>
    /// <param name="description">The classifier description the name was built from.</param>
    /// <param name="categoryNames">The Revit category names of the position rows.</param>
    /// <param name="fieldNames">The checked parameter names, in first-appearance order.</param>
    /// <param name="warnings">Non-blocking notes about the position rows, e.g. differing descriptions.</param>
    public ScheduleSpec(
        string name,
        string? code,
        string description,
        IReadOnlyList<string> categoryNames,
        IReadOnlyList<string> fieldNames,
        IReadOnlyList<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("The schedule name must not be empty.", nameof(name));
        if (categoryNames is null)
            throw new ArgumentNullException(nameof(categoryNames));
        if (categoryNames.Count == 0)
            throw new ArgumentException("The schedule needs at least one category.", nameof(categoryNames));

        Name = name;
        Code = code;
        Description = description ?? string.Empty;
        CategoryNames = categoryNames.ToList();
        FieldNames = fieldNames?.ToList() ?? throw new ArgumentNullException(nameof(fieldNames));
        Warnings = warnings?.ToList() ?? throw new ArgumentNullException(nameof(warnings));
    }

    /// <summary>
    ///     The schedule name, unique within the batch.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     The classifier code the schedule is filtered by, or <see langword="null" />.
    /// </summary>
    public string? Code { get; }

    /// <summary>
    ///     The classifier description.
    /// </summary>
    public string Description { get; }

    /// <summary>
    ///     The Revit category names the schedule spans, in first-appearance order.
    /// </summary>
    public IReadOnlyList<string> CategoryNames { get; }

    /// <summary>
    ///     The checked parameter names, in first-appearance order.
    /// </summary>
    public IReadOnlyList<string> FieldNames { get; }

    /// <summary>
    ///     Non-blocking notes about the position rows this spec was built from.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }
}
