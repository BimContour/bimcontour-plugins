using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     Deterministic synthetic element snapshots for the model-comparer tests. Every value is fixed,
///     so no test depends on a Revit document, the clock or a random generator.
/// </summary>
internal static class TestData
{
    public const string DefaultCategory = "Стены";
    public const string DefaultFamily = "Базовая стена";
    public const string DefaultType = "Стена 200";
    public const string DefaultName = "Стена";
    public const string DefaultLevel = "Уровень 1";

    /// <summary>An element snapshot with the default display fields; every field can be overridden.</summary>
    public static ElementSnapshot Snapshot(
        long elementId,
        string uniqueId,
        string? code = null,
        string category = DefaultCategory,
        string family = DefaultFamily,
        string type = DefaultType,
        string name = DefaultName,
        string level = DefaultLevel,
        bool isRoom = false,
        string? sourceKey = null,
        string? sourceName = null,
        ElementGeometry? geometry = null) =>
        new(elementId, uniqueId, category, family, type, name, level, code, isRoom, sourceKey, sourceName, geometry);

    /// <summary>
    ///     A geometry fingerprint with the given bounds (millimetres) and volume (cubic metres). The
    ///     defaults are a one-metre cube.
    /// </summary>
    public static ElementGeometry Geometry(
        double minX = 0,
        double minY = 0,
        double minZ = 0,
        double maxX = 1000,
        double maxY = 1000,
        double maxZ = 1000,
        double volume = 1) =>
        new(new GeometryBounds(minX, minY, minZ, maxX, maxY, maxZ), volume);

    /// <summary>
    ///     One-line order-sensitive description of a row: kind, source, both ids, display fields and
    ///     both codes. Comparing this string is exactly what the determinism tests need.
    /// </summary>
    public static string Describe(ComparisonRow row) => string.Join(
        "|",
        row.Kind.ToString(),
        row.SourceKey,
        row.SourceName,
        row.UniqueId,
        row.OriginalElementId?.ToString() ?? "-",
        row.ModifiedElementId?.ToString() ?? "-",
        row.CategoryName,
        row.FamilyName,
        row.TypeName,
        row.Name,
        row.LevelName,
        row.OriginalCode,
        row.ModifiedCode);

    public static string Describe(ComparisonReport report) =>
        string.Join(Environment.NewLine, report.Rows.Select(Describe));

    /// <summary>Order-sensitive one-line description of the category breakdown, counters included.</summary>
    public static string DescribeCategories(IEnumerable<CategoryComparison> categories) => string.Join(
        ";",
        categories.Select(category =>
            $"{category.CategoryName}: o{category.OriginalCount} m{category.ModifiedCount} " +
            $"p{category.MatchedCount} a{category.OnlyInOriginalCount} b{category.OnlyInModifiedCount} " +
            $"c{category.CodeChangedCount} d{category.CodeAddedCount} e{category.CodeLostCount} " +
            $"x{category.DifferenceCount}"));

    /// <summary>
    ///     One-line order-sensitive description of a matched pair: the source, the unique id, both
    ///     element ids, both codes and the code-matched flag.
    /// </summary>
    public static string Describe(MatchedElementPair pair) => string.Join(
        "|",
        pair.SourceKey,
        pair.SourceName,
        pair.UniqueId,
        pair.OriginalElementId,
        pair.ModifiedElementId,
        pair.OriginalCode,
        pair.ModifiedCode,
        pair.CodeMatched);

    /// <summary>Order-sensitive one-line description of the matched pairs of a report.</summary>
    public static string DescribePairs(ComparisonReport report) =>
        string.Join(Environment.NewLine, report.MatchedPairs.Select(Describe));

    /// <summary>One matched pair from two element snapshots with the given codes.</summary>
    public static MatchedElementPair Pair(
        long originalId,
        long modifiedId,
        string uniqueId,
        string? originalCode = null,
        string? modifiedCode = null,
        bool originalIsRoom = false,
        bool modifiedIsRoom = false) =>
        new(
            Snapshot(originalId, uniqueId, originalCode, isRoom: originalIsRoom),
            Snapshot(modifiedId, uniqueId, modifiedCode, isRoom: modifiedIsRoom));

    /// <summary>The row kinds in report order, for the ordering tests.</summary>
    public static string DescribeKinds(ComparisonReport report) =>
        string.Join(";", report.Rows.Select(row => row.Kind.ToString()));
}
