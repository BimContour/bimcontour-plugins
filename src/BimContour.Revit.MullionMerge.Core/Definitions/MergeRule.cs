using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.MullionMerge.Core.Definitions;

/// <summary>A curtain-wall type that has instances in the active document.</summary>
public sealed record CurtainWallTypeInfo(long TypeId, string Name, int Count);

/// <summary>Configurable matching rule: panel and mullion type patterns, multi-bay mode and tolerance.</summary>
public sealed record MergeRule
{
    public MergeRule(string lowerPanelTypePattern, string upperPanelTypePattern, string mullionTypePattern)
        : this(
            new[] { lowerPanelTypePattern },
            new[] { upperPanelTypePattern },
            new[] { mullionTypePattern },
            MergeDefaults.DefaultAllowMultiBay,
            MergeDefaults.GeometryToleranceMm)
    {
    }

    public MergeRule(
        IEnumerable<string> lowerPanelTypePatterns,
        IEnumerable<string> upperPanelTypePatterns,
        IEnumerable<string> mullionTypePatterns,
        bool allowMultiBay,
        double geometryToleranceMm)
    {
        if (lowerPanelTypePatterns is null) throw new ArgumentNullException(nameof(lowerPanelTypePatterns));
        if (upperPanelTypePatterns is null) throw new ArgumentNullException(nameof(upperPanelTypePatterns));
        if (mullionTypePatterns is null) throw new ArgumentNullException(nameof(mullionTypePatterns));
        if (double.IsNaN(geometryToleranceMm) || double.IsInfinity(geometryToleranceMm) || geometryToleranceMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(geometryToleranceMm), "Tolerance must be a positive finite number.");

        LowerPanelTypePatterns = Normalize(lowerPanelTypePatterns, nameof(lowerPanelTypePatterns));
        UpperPanelTypePatterns = Normalize(upperPanelTypePatterns, nameof(upperPanelTypePatterns));
        MullionTypePatterns = Normalize(mullionTypePatterns, nameof(mullionTypePatterns));
        AllowMultiBay = allowMultiBay;
        GeometryToleranceMm = geometryToleranceMm;
    }

    /// <summary>The default rule from the inspected A/B model families.</summary>
    public static MergeRule Default { get; } = new(
        MergeDefaults.LowerPanelTypePatterns,
        MergeDefaults.UpperPanelTypePatterns,
        MergeDefaults.MullionTypePatterns,
        MergeDefaults.DefaultAllowMultiBay,
        MergeDefaults.GeometryToleranceMm);

    public IReadOnlyList<string> LowerPanelTypePatterns { get; }

    public IReadOnlyList<string> UpperPanelTypePatterns { get; }

    public IReadOnlyList<string> MullionTypePatterns { get; }

    public bool AllowMultiBay { get; }

    public double GeometryToleranceMm { get; }

    /// <summary>Splits the text from a settings field into trimmed, non-empty, distinct type patterns.</summary>
    public static IReadOnlyList<string> ParsePatterns(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        return text!
            .Split(new[] { '\r', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(item => item.Trim())
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string[] Normalize(IEnumerable<string> patterns, string parameterName)
    {
        var result = patterns
            .Select(pattern => RequirePattern(pattern, parameterName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (result.Length == 0) throw new ArgumentException("At least one type pattern is required.", parameterName);
        return result;
    }

    private static string RequirePattern(string? value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Type pattern must not be empty.", parameterName);
        return value!.Trim();
    }
}
