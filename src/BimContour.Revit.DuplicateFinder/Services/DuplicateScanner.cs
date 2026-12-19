using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Geometry;
using BimContour.Revit.DuplicateFinder.Core.Units;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     Scans the whole document for elements of the selected categories and runs the Core detector. The
///     document is read on the Revit thread; the returned result carries the document key, so the window
///     can tell whether the rows still belong to the document the user is looking at.
/// </summary>
public sealed class DuplicateScanner
{
    private readonly ElementSnapshotBuilder _snapshotBuilder;
    private readonly DuplicateDetector _detector;
    private readonly CategoryCatalog _categoryCatalog;
    private readonly ILogger<DuplicateScanner> _logger;

    /// <summary>Creates the scanner.</summary>
    /// <param name="snapshotBuilder">The builder of the per-element snapshots.</param>
    /// <param name="detector">The Core detector that matches the snapshots.</param>
    /// <param name="categoryCatalog">The catalog that resolves the selected category names to ids.</param>
    /// <param name="logger">The logger of unreadable elements.</param>
    public DuplicateScanner(
        ElementSnapshotBuilder snapshotBuilder,
        DuplicateDetector detector,
        CategoryCatalog categoryCatalog,
        ILogger<DuplicateScanner> logger)
    {
        _snapshotBuilder = snapshotBuilder;
        _detector = detector;
        _categoryCatalog = categoryCatalog;
        _logger = logger;
    }

    /// <summary>
    ///     Reads every element of the selected categories and returns the groups whose geometry
    ///     coincides within <paramref name="toleranceMm" /> or whose shared nested component carries the
    ///     same classification code as its parent. Reads the model only: nothing is written, no
    ///     transaction is opened.
    /// </summary>
    /// <param name="document">The document to scan.</param>
    /// <param name="toleranceMm">The geometry tolerance, in millimetres.</param>
    /// <param name="sameHostWallOnly">Whether a pair must share the host element to be compared.</param>
    /// <param name="categoryNames">
    ///     The portable <c>BuiltInCategory</c> names of the categories to scan; an empty or unresolvable
    ///     list scans nothing.
    /// </param>
    /// <param name="codeParameterName">The classification code parameter name (type parameter first).</param>
    /// <param name="detectNestedByCode">
    ///     Whether a shared nested component with the parent's classification code is a duplicate.
    /// </param>
    /// <param name="excludedCodes">
    ///     Placeholder codes (such as «999») that never make a nested pair a duplicate, separated by
    ///     commas/semicolons.
    /// </param>
    /// <param name="preferFilledCodeAsPrimary">
    ///     Whether «Основной» prefers the element with a filled classification code among the readable
    ///     ids; nested groups still keep their parent.
    /// </param>
    public DuplicateScanResult Scan(
        Document document,
        double toleranceMm,
        bool sameHostWallOnly,
        IReadOnlyList<string> categoryNames,
        string codeParameterName,
        bool detectNestedByCode,
        string excludedCodes,
        bool preferFilledCodeAsPrimary)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (categoryNames is null) throw new ArgumentNullException(nameof(categoryNames));

        var documentKey = DocumentIdentity.Key(document) ?? string.Empty;

        var categoryIds = _categoryCatalog.ResolveCategoryIds(document, categoryNames);
        if (categoryIds.Count == 0)
            return new DuplicateScanResult(
                new DuplicateReport(Array.Empty<DuplicateCluster>(), 0, 0),
                documentKey);

        var elements = document.CollectElements()
            .WherePasses(new ElementMulticategoryFilter(categoryIds.ToList()))
            .Instances()
            .ToElements();

        var snapshots = new List<ElementSnapshot>(elements.Count);
        foreach (var element in elements)
        {
            try
            {
                snapshots.Add(_snapshotBuilder.Build(document, element, codeParameterName));
            }
            catch (Exception exception)
            {
                // The builder is defensive already; an element it cannot describe at all still counts
                // as scanned and is reported as «без геометрии» instead of aborting the run.
                _logger.LogDebug(
                    exception,
                    "DuplicateFinder: элемент {ElementId} не прочитан.",
                    ReadElementId(element));
                snapshots.Add(UnreadableSnapshot(element));
            }
        }

        var options = new DuplicateDetectionOptions
        {
            Tolerance = UnitConverter.MillimetersToFeet(toleranceMm),
            SameHostWallOnly = sameHostWallOnly,
            DetectNestedByCode = detectNestedByCode,
            PreferFilledCodeAsPrimary = preferFilledCodeAsPrimary,
            ExcludedCodes = CodeListParser.Parse(excludedCodes)
        };

        var report = _detector.Detect(snapshots, options);
        return new DuplicateScanResult(report, documentKey);
    }

    /// <summary>
    ///     The snapshot of an element no field of which could be read: only the identity is kept, so the
    ///     element takes part in the count and is reported as «без геометрии».
    /// </summary>
    private static ElementSnapshot UnreadableSnapshot(Element element) => new(
        ReadElementId(element),
        string.Empty,
        0,
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty,
        0,
        string.Empty,
        Bounds3.Empty);

    private static long ReadElementId(Element element)
    {
        try
        {
            return element.Id.ToLong();
        }
        catch
        {
            return 0;
        }
    }
}
