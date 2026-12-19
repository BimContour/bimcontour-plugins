using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     The aggregate of a validation run for the report diagrams: totals per status, per category
///     and the most frequent missing parameters.
/// </summary>
public sealed class ValidationSummary
{
    private ValidationSummary(
        int total,
        IReadOnlyDictionary<ValidationStatus, int> statusCounts,
        IReadOnlyList<CategorySummary> categories,
        IReadOnlyList<MissingParameterCount> topMissingParameters)
    {
        Total = total;
        StatusCounts = statusCounts;
        Categories = categories;
        TopMissingParameters = topMissingParameters;
    }

    /// <summary>The number of validated elements, including the non-participating ones.</summary>
    public int Total { get; }

    /// <summary>The element counts per status; every status is present, zero when none.</summary>
    public IReadOnlyDictionary<ValidationStatus, int> StatusCounts { get; }

    /// <summary>The number of elements with <see cref="ValidationStatus.Ok" />.</summary>
    public int OkCount => StatusCounts[ValidationStatus.Ok];

    /// <summary>The number of elements with <see cref="ValidationStatus.NotParticipating" />.</summary>
    public int NotParticipatingCount => StatusCounts[ValidationStatus.NotParticipating];

    /// <summary>The number of elements with <see cref="ValidationStatus.MissingCode" />.</summary>
    public int MissingCodeCount => StatusCounts[ValidationStatus.MissingCode];

    /// <summary>The number of elements with <see cref="ValidationStatus.InvalidCode" />.</summary>
    public int InvalidCodeCount => StatusCounts[ValidationStatus.InvalidCode];

    /// <summary>The number of elements with <see cref="ValidationStatus.MissingRequired" />.</summary>
    public int MissingRequiredCount => StatusCounts[ValidationStatus.MissingRequired];

    /// <summary>The number of elements with <see cref="ValidationStatus.InvalidValue" />.</summary>
    public int InvalidValueCount => StatusCounts[ValidationStatus.InvalidValue];

    /// <summary>The categories ordered by total descending, then by name.</summary>
    public IReadOnlyList<CategorySummary> Categories { get; }

    /// <summary>
    ///     The missing parameters ordered by the number of elements descending, then by name. Contains
    ///     only the parameters actually found missing.
    /// </summary>
    public IReadOnlyList<MissingParameterCount> TopMissingParameters { get; }

    internal static ValidationSummary Create(IReadOnlyList<ElementRecord> records)
    {
        var statusCounts = CreateStatusCounts();
        var categoryCounts = new Dictionary<string, Dictionary<ValidationStatus, int>>(StringComparer.Ordinal);
        var missingCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var record in records)
        {
            statusCounts[record.Status]++;

            if (!categoryCounts.TryGetValue(record.CategoryName, out var categoryStatusCounts))
            {
                categoryStatusCounts = CreateStatusCounts();
                categoryCounts.Add(record.CategoryName, categoryStatusCounts);
            }

            categoryStatusCounts[record.Status]++;

            foreach (var parameterName in record.MissingParameters)
                missingCounts[parameterName] = missingCounts.TryGetValue(parameterName, out var count) ? count + 1 : 1;
        }

        var categories = categoryCounts
            .Select(pair => new CategorySummary(pair.Key, pair.Value.Values.Sum(), pair.Value))
            .OrderByDescending(category => category.Total)
            .ThenBy(category => category.CategoryName, StringComparer.Ordinal)
            .ToList();

        var topMissingParameters = missingCounts
            .Select(pair => new MissingParameterCount(pair.Key, pair.Value))
            .OrderByDescending(parameter => parameter.Count)
            .ThenBy(parameter => parameter.ParameterName, StringComparer.Ordinal)
            .ToList();

        return new ValidationSummary(records.Count, statusCounts, categories, topMissingParameters);
    }

    private static Dictionary<ValidationStatus, int> CreateStatusCounts()
    {
        var counts = new Dictionary<ValidationStatus, int>();
        foreach (var status in (ValidationStatus[])Enum.GetValues(typeof(ValidationStatus)))
            counts.Add(status, 0);

        return counts;
    }
}
