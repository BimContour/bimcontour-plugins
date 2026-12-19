using System;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     The validation outcome of one element category: the element count and the counts per status.
/// </summary>
public sealed class CategorySummary
{
    internal CategorySummary(
        string categoryName,
        int total,
        IReadOnlyDictionary<ValidationStatus, int> statusCounts)
    {
        CategoryName = categoryName ?? throw new ArgumentNullException(nameof(categoryName));
        Total = total;
        StatusCounts = statusCounts ?? throw new ArgumentNullException(nameof(statusCounts));
    }

    /// <summary>The display name of the category.</summary>
    public string CategoryName { get; }

    /// <summary>The number of elements of the category.</summary>
    public int Total { get; }

    /// <summary>The element counts per status; every status is present, zero when none.</summary>
    public IReadOnlyDictionary<ValidationStatus, int> StatusCounts { get; }
}
