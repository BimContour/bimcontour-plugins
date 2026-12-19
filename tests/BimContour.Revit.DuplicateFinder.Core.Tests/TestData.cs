using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Geometry;
using BimContour.Revit.DuplicateFinder.Core.Units;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

/// <summary>
///     Deterministic synthetic elements and boxes for the duplicate-finder tests. Every value is a fixed
///     number, so no test depends on a Revit document, the clock or a random generator.
/// </summary>
internal static class TestData
{
    /// <summary>The spec's default tolerance, 20 mm, in Revit's internal unit (feet).</summary>
    public const double Tolerance20Mm = 20 * UnitConverter.FeetPerMillimeter;

    /// <summary>The default category id: <c>OST_Doors</c>, the category the v1 detector was written for.</summary>
    public const long DefaultCategoryId = -2000023;

    /// <summary>The default category name, shown in the results table as «Двери».</summary>
    public const string DefaultCategoryName = "Двери";

    /// <summary>Element width in feet: deliberately different from the thickness, so the 90° swap is visible.</summary>
    public const double ElementWidth = 3.0;

    /// <summary>Element thickness in feet — the box's second horizontal extent.</summary>
    public const double ElementThickness = 0.5;

    public const double ElementHeight = 7.0;

    private const long DefaultHostId = 100;

    /// <summary>A box built from its centre and per-axis size.</summary>
    public static Bounds3 Box(Point3 center, Point3 size) => new(
        new Point3(center.X - size.X / 2, center.Y - size.Y / 2, center.Z - size.Z / 2),
        new Point3(center.X + size.X / 2, center.Y + size.Y / 2, center.Z + size.Z / 2));

    public static Bounds3 Box(
        double centerX,
        double centerY,
        double centerZ,
        double sizeX,
        double sizeY,
        double sizeZ) =>
        Box(new Point3(centerX, centerY, centerZ), new Point3(sizeX, sizeY, sizeZ));

    /// <summary>A box from its two corners; the corners are given in min/max order.</summary>
    public static Bounds3 BoxFromCorners(
        double minX,
        double minY,
        double minZ,
        double maxX,
        double maxY,
        double maxZ) =>
        new(new Point3(minX, minY, minZ), new Point3(maxX, maxY, maxZ));

    /// <summary>A 3 × 0.5 × 7 ft element box; the non-square plan is what makes the axis swap observable.</summary>
    public static Bounds3 ElementBox(double centerX = 0, double centerY = 0, double centerZ = 0) =>
        Box(centerX, centerY, centerZ, ElementWidth, ElementThickness, ElementHeight);

    public static ElementSnapshot Element(
        long elementId,
        Bounds3 bounds,
        long hostId = DefaultHostId,
        string mark = "",
        long superComponentId = 0,
        string classificationCode = "",
        long categoryId = DefaultCategoryId,
        string categoryName = DefaultCategoryName,
        Axis3 axis = default) =>
        new(
            elementId,
            $"uid-{elementId}",
            categoryId,
            categoryName,
            "Уровень 1",
            "Семейство 1",
            "Тип 1",
            mark,
            hostId,
            hostId > 0 ? "Основа 1" : string.Empty,
            bounds,
            superComponentId,
            classificationCode,
            axis);

    public static ElementSnapshot Element(
        long elementId,
        double centerX,
        double centerY = 0,
        double centerZ = 0,
        long hostId = DefaultHostId) =>
        Element(elementId, ElementBox(centerX, centerY, centerZ), hostId);

    /// <summary>Detection options filled in millimetres, the way the window's «Допуск, мм» field is.</summary>
    public static DuplicateDetectionOptions Options(double toleranceMm = 20, bool sameHostWallOnly = true) => new()
    {
        Tolerance = UnitConverter.MillimetersToFeet(toleranceMm),
        SameHostWallOnly = sameHostWallOnly
    };

    /// <summary>A cluster built by hand for the summary-text tests; the deviations are not used there.</summary>
    public static DuplicateCluster Cluster(int number, params long[] elementIds) =>
        BuildCluster(DuplicateKind.Geometry, number, elementIds);

    /// <summary>A nested-code cluster built by hand for the summary-text tests.</summary>
    public static DuplicateCluster NestedCluster(int number, params long[] elementIds) =>
        BuildCluster(DuplicateKind.Nested, number, elementIds);

    private static DuplicateCluster BuildCluster(DuplicateKind kind, int number, long[] elementIds)
    {
        var elements = new ElementSnapshot[elementIds.Length];
        var members = new DuplicateMember[elementIds.Length];
        for (var index = 0; index < elementIds.Length; index++)
        {
            elements[index] = Element(elementIds[index], ElementBox());
            members[index] = new DuplicateMember(elements[index], index == 0, 0, 0, 100);
        }

        return new DuplicateCluster(number, elements[0], members, kind);
    }

    /// <summary>The element ids of a cluster's members in the order the report keeps them.</summary>
    public static long[] MemberIds(DuplicateCluster cluster) =>
        cluster.Members.Select(member => member.Element.ElementId).ToArray();

    /// <summary>
    ///     One-line description of a report: group number, primary id and member ids. Comparing this
    ///     string is order-sensitive, which is exactly what the determinism tests need.
    /// </summary>
    public static string Describe(DuplicateReport report) => string.Join(
        ";",
        report.Clusters.Select(cluster =>
            $"{cluster.Number}:{cluster.Primary.ElementId}->{string.Join(",", MemberIds(cluster))}"));
}
