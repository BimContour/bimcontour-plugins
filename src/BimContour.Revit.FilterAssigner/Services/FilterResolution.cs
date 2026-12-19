using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     The elements a filter matched, how many were dropped by the excluded categories, and an
///     optional warning that explains why the result is empty (for example, a missing parameter).
/// </summary>
public sealed class FilterResolution
{
    public FilterResolution(IReadOnlyList<Element> elements, int excludedCount, string? warning)
    {
        Elements = elements ?? throw new ArgumentNullException(nameof(elements));
        ExcludedCount = excludedCount;
        Warning = warning;
    }

    public IReadOnlyList<Element> Elements { get; }

    public int ExcludedCount { get; }

    /// <summary>The reason the filter matched nothing; <see langword="null" /> on success.</summary>
    public string? Warning { get; }
}
