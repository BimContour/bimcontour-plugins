using System;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     A sorting/grouping entry of a schedule.
/// </summary>
public sealed class SortGroupField
{
    /// <summary>
    ///     Creates the entry. Fails fast on an empty field name.
    /// </summary>
    public SortGroupField(string field, bool ascending, bool group)
    {
        Field = string.IsNullOrWhiteSpace(field)
            ? throw new ArgumentException("Sort field is required", nameof(field))
            : field;
        Ascending = ascending;
        Group = group;
    }

    public string Field { get; }

    public bool Ascending { get; }

    public bool Group { get; }
}
