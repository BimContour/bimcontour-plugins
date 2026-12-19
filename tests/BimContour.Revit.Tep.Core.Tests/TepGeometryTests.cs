using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Methods;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

internal static class PolygonFactory
{
    public static TepPoint2 P(double x, double y) => new(x, y);

    public static IReadOnlyList<TepPoint2> Rect(double x, double y, double width, double height) => new[]
    {
        P(x, y), P(x + width, y), P(x + width, y + height), P(x, y + height)
    };

    /// <summary>Четыре полосы, образующие замкнутое кольцо шириной strip и внешним размером size.</summary>
    public static IReadOnlyList<IReadOnlyList<TepPoint2>> Ring(double size, double strip) => new[]
    {
        Rect(0, 0, size, strip),
        Rect(0, size - strip, size, strip),
        Rect(0, strip, strip, size - 2 * strip),
        Rect(size - strip, strip, strip, size - 2 * strip)
    };

    public static TepModelSnapshot Snapshot(
        IReadOnlyList<TepLevelInfo> levels,
        IReadOnlyList<TepElementRecord> elements,
        IReadOnlyList<TepDocumentInfo>? documents = null) =>
        new(
            documents ?? new[] { new TepDocumentInfo("active", "Модель", "C:\\model.rvt", false, null) },
            levels,
            elements);
}

public sealed class TepContourUnionTests
{
    [Test]
    public async Task Union_OverlappingRectangles_ComputesOuterAreaAndPerimeter()
    {
        var polygons = new[]
        {
            PolygonFactory.Rect(0, 0, 10, 10),
            PolygonFactory.Rect(5, 5, 10, 10)
        };

        TepContourUnionResult result = TepContourUnion.Union(polygons, 0, 1);

        await Assert.That(Math.Round(result.AreaSquareMeters, 3)).IsEqualTo(175d);
        await Assert.That(Math.Round(result.PerimeterMeters, 3)).IsEqualTo(60d);
        await Assert.That(result.OuterContourCount).IsEqualTo(1);
    }

    [Test]
    public async Task Union_RingOfWallStrips_KeepsOuterContourArea()
    {
        TepContourUnionResult result = TepContourUnion.Union(PolygonFactory.Ring(10, 0.2), 0, 1);

        await Assert.That(Math.Round(result.AreaSquareMeters, 3)).IsEqualTo(100d);
        await Assert.That(Math.Round(result.PerimeterMeters, 3)).IsEqualTo(40d);
        await Assert.That(result.HoleCount).IsGreaterThanOrEqualTo(1);
    }

    [Test]
    public async Task Union_GapClosing_BridgesSmallCollinearGaps()
    {
        // Две коллинеарные полосы с разрывом 4 см: без замыкания это два контура, с замыканием — один.
        var strips = new List<IReadOnlyList<TepPoint2>>
        {
            PolygonFactory.Rect(0, 0, 4.98, 0.2),
            PolygonFactory.Rect(5.02, 0, 4.98, 0.2)
        };

        TepContourUnionResult raw = TepContourUnion.Union(strips, 0, 0.1);
        TepContourUnionResult closed = TepContourUnion.Union(strips, 0.05, 0.1);

        await Assert.That(raw.OuterContourCount).IsEqualTo(2);
        await Assert.That(closed.OuterContourCount).IsEqualTo(1);
        await Assert.That(Math.Round(closed.AreaSquareMeters, 2)).IsEqualTo(2d);
    }

    [Test]
    public async Task Union_EmptyInput_ReturnsEmptyResult()
    {
        TepContourUnionResult result = TepContourUnion.Union(Array.Empty<IReadOnlyList<TepPoint2>>(), 0, 1);

        await Assert.That(result.OuterContourCount).IsEqualTo(0);
        await Assert.That(result.AreaSquareMeters).IsEqualTo(0d);
    }
}

public sealed class TepFloorGeometryTests
{
    private static TepSettings Settings() => new();

    internal static TepModelSnapshot Model()
    {
        var levels = new[]
        {
            new TepLevelInfo("active", "Этаж_-01", -3, -1),
            new TepLevelInfo("active", "Этаж_01", 0, 1),
            new TepLevelInfo("active", "Этаж_02", 3, 2),
            new TepLevelInfo("active", "Этаж_03", 6, 3)
        };
        var elements = new List<TepElementRecord>
        {
            // Этаж -1: плита КР 8×8 (площадь позиции 2 берётся по плите, а не по контуру).
            SnapshotFactory.Element("Перекрытия", -1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 8, 8),
                elementId: 1, typeCode: "08.01.07", area: 64, levelName: "Этаж_-01"),
            // Этаж 1: плита 10×10 + стены-кольцо + перегородка в стороне (исключается кодом 09.02).
            SnapshotFactory.Element("Перекрытия", 1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 10, 10), elementId: 2),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(0, 0, 10, 0.2), elementId: 3, typeCode: "11.01.03.01.04"),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(0, 9.8, 10, 0.2), elementId: 4, typeCode: "11.01.03.01.04"),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(0, 0.2, 0.2, 9.6), elementId: 5, typeCode: "11.01.03.01.04"),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(9.8, 0.2, 0.2, 9.6), elementId: 6, typeCode: "11.01.03.01.04"),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(20, 0, 1, 1), elementId: 7, typeCode: "09.02"),
            // Этаж 2: плита 9×10.
            SnapshotFactory.Element("Перекрытия", 2, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 9, 10), elementId: 8),
            // Этаж 3: плита 5×5 и кровля, чтобы у этажа были контур и высота.
            SnapshotFactory.Element("Перекрытия", 3, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 5, 5), elementId: 11),
            SnapshotFactory.Element("Крыши", 3, TepElementKind.Roof, minZ: 8.8, maxZ: 9, elementId: 12, typeCode: "08.01.07"),
            // Ж/б балка надземной части для высоты НЧ.
            SnapshotFactory.Element("Каркас несущий", 2, TepElementKind.Beam, minZ: 9.4, maxZ: 10, elementId: 9, typeCode: "08.01.08"),
            // Фундаментная плита для высоты ПЧ и площади ФП.
            SnapshotFactory.Element("Фундамент несущей конструкции", -1, TepElementKind.FoundationSlab, minZ: -12, maxZ: -11.8,
                elementId: 10, typeCode: "08.01.01", area: 150, underground: true)
        };
        return PolygonFactory.Snapshot(levels, elements);
    }

    [Test]
    public async Task Contour_Floor1_SlabAndWalls_GivesFootprintAreaAndPerimeter()
    {
        TepModelSnapshot snapshot = TepFloorGeometryTests.Model();
        var context = new TepCalculationContext(snapshot, Settings(), Array.Empty<string>());

        TepFloorContour contour = context.Geometry.GetContour(1);

        await Assert.That(contour.HasValue).IsTrue();
        await Assert.That(Math.Round(contour.AreaSquareMeters, 2)).IsEqualTo(100d);
        await Assert.That(Math.Round(contour.PerimeterMeters, 2)).IsEqualTo(40d);
        await Assert.That(contour.Source).IsEqualTo(TepContourSource.SlabsAndWalls);
        await Assert.That(contour.OuterContours.Count).IsGreaterThanOrEqualTo(1);
        await Assert.That(contour.OuterContours[0].Count).IsGreaterThanOrEqualTo(4);
    }

    [Test]
    public async Task Contour_ExposesSourceElementsForSelectionInModel()
    {
        TepModelSnapshot snapshot = TepFloorGeometryTests.Model();
        var context = new TepCalculationContext(snapshot, Settings(), Array.Empty<string>());

        TepFloorContour contour = context.Geometry.GetContour(1);

        // Плита 2 и наружные стены 3–6; перегородка 7 исключена кодом 09.02 и в контур не входит.
        await Assert.That(contour.SourceElements.Select(element => element.ElementId).OrderBy(id => id))
            .IsEquivalentTo(new long[] { 2, 3, 4, 5, 6 });
        await Assert.That(contour.SourceElements.Count(element => element.Kind == TepElementKind.Wall)).IsEqualTo(4);
        await Assert.That(contour.SourceElements.Count(element => element.Kind == TepElementKind.Floor)).IsEqualTo(1);
        await Assert.That(contour.SourceElements.All(element => element.DocumentKey == "active")).IsTrue();
    }

    [Test]
    public async Task Contour_ExcludedPartitionCode_DoesNotCreateExtraContour()
    {
        TepModelSnapshot snapshot = TepFloorGeometryTests.Model();
        var settings = Settings();
        settings.ContourGapClosingMeters = 0;
        var context = new TepCalculationContext(snapshot, settings, Array.Empty<string>());
        TepFloorContour withExclusion = context.Geometry.GetContour(1);

        var settingsAll = Settings();
        settingsAll.ExcludedWallCodePrefixes = new List<string>();
        settingsAll.AboveGroundWallTypeCodes = new List<string>();
        var contextAll = new TepCalculationContext(snapshot, settingsAll, Array.Empty<string>());
        TepFloorContour withPartition = contextAll.Geometry.GetContour(1);

        await Assert.That(Math.Round(withExclusion.AreaSquareMeters, 2)).IsEqualTo(100d);
        await Assert.That(withPartition.AreaSquareMeters).IsGreaterThan(withExclusion.AreaSquareMeters);
    }

    [Test]
    public async Task Contour_Underground_IgnoresWallsOutsideKrCodes()
    {
        // Этаж -1: плита 10×10, стены КР 08.01.03 по её контуру и отдельная стена котлована (СВГ)
        // с другим кодом в стороне: в контур подземной части входят только стены КР.
        var levels = new[] { new TepLevelInfo("active", "Этаж_-01", -3, -1) };
        var elements = new List<TepElementRecord>
        {
            SnapshotFactory.Element("Перекрытия", -1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 10, 10), elementId: 1)
        };
        var id = 2L;
        foreach (IReadOnlyList<TepPoint2> strip in PolygonFactory.Ring(10, 0.2))
        {
            elements.Add(SnapshotFactory.Element("Стены", -1, TepElementKind.Wall, footprint: strip, elementId: id++, typeCode: "08.01.03"));
        }

        elements.Add(SnapshotFactory.Element("Стены", -1, TepElementKind.Wall,
            footprint: PolygonFactory.Rect(20, 0, 6, 0.6), elementId: 99, typeCode: "08.01.02"));

        var context = new TepCalculationContext(PolygonFactory.Snapshot(levels, elements), Settings(), Array.Empty<string>());
        TepFloorContour contour = context.Geometry.GetContour(-1);

        await Assert.That(Math.Round(contour.AreaSquareMeters, 2)).IsEqualTo(100d);
        await Assert.That(Math.Round(contour.PerimeterMeters, 2)).IsEqualTo(40d);
        await Assert.That(contour.WallCount).IsEqualTo(4);
        await Assert.That(contour.WallTypeCodes.Count).IsEqualTo(1);
        await Assert.That(contour.WallTypeCodes[0].Code).IsEqualTo("08.01.03");
        await Assert.That(contour.WallTypeCodes[0].Count).IsEqualTo(4);
        await Assert.That(contour.SourceElements.Any(element => element.ElementId == 99)).IsFalse();
    }

    [Test]
    public async Task Contour_AboveGround_IgnoresWallsOutsideFacadeCodes()
    {
        // Этаж 1: плита 10×10 и отдельный остров стены КР 08.01.03 в стороне. В контур НЧ он не входит,
        // а без списка кодов стен НЧ (пусто — все стены) — входит.
        var levels = new[] { new TepLevelInfo("active", "Этаж_01", 0, 1) };
        var elements = new List<TepElementRecord>
        {
            SnapshotFactory.Element("Перекрытия", 1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 10, 10), elementId: 1),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(20, 0, 10, 10), elementId: 2, typeCode: "08.01.03")
        };
        TepModelSnapshot snapshot = PolygonFactory.Snapshot(levels, elements);

        TepFloorContour filtered = new TepCalculationContext(snapshot, Settings(), Array.Empty<string>()).Geometry.GetContour(1);

        var allWalls = Settings();
        allWalls.AboveGroundWallTypeCodes = new List<string>();
        TepFloorContour unfiltered = new TepCalculationContext(snapshot, allWalls, Array.Empty<string>()).Geometry.GetContour(1);

        await Assert.That(Math.Round(filtered.AreaSquareMeters, 2)).IsEqualTo(100d);
        await Assert.That(unfiltered.AreaSquareMeters).IsGreaterThan(filtered.AreaSquareMeters);
        await Assert.That(filtered.WallCount).IsEqualTo(0);
    }

    [Test]
    public async Task Contour_IncludesFoundationSlabFootprint()
    {
        // Этаж -1: перекрытие 8×8 и фундаментная плита 12×12 с кодом 08.01.01 — ФП входит в контур
        // подземной части; плита с другим кодом в контур не входит.
        var levels = new[] { new TepLevelInfo("active", "Этаж_-01", -3, -1) };
        var elements = new List<TepElementRecord>
        {
            SnapshotFactory.Element("Перекрытия", -1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 8, 8), elementId: 1),
            SnapshotFactory.Element("Фундамент несущей конструкции", -1, TepElementKind.FoundationSlab,
                footprint: PolygonFactory.Rect(0, 0, 12, 12), elementId: 2, typeCode: "08.01.01"),
            SnapshotFactory.Element("Фундамент несущей конструкции", -1, TepElementKind.FoundationSlab,
                footprint: PolygonFactory.Rect(30, 0, 5, 5), elementId: 3, typeCode: "08.01.05")
        };

        var context = new TepCalculationContext(PolygonFactory.Snapshot(levels, elements), Settings(), Array.Empty<string>());
        TepFloorContour contour = context.Geometry.GetContour(-1);

        await Assert.That(Math.Round(contour.AreaSquareMeters, 2)).IsEqualTo(144d);
        await Assert.That(Math.Round(contour.PerimeterMeters, 2)).IsEqualTo(48d);
        await Assert.That(contour.FoundationSlabCount).IsEqualTo(1);
        await Assert.That(contour.SourceElements.Any(element => element.ElementId == 3)).IsFalse();
    }

    [Test]
    public async Task Contour_FloorWithoutGeometry_HasNoValue()
    {
        TepModelSnapshot snapshot = TepFloorGeometryTests.Model();
        var context = new TepCalculationContext(snapshot, Settings(), Array.Empty<string>());

        TepFloorContour contour = context.Geometry.GetContour(4);

        await Assert.That(contour.HasValue).IsFalse();
        await Assert.That(contour.Note).IsNotNull();
    }

    [Test]
    public async Task Contour_OnlyWalls_IsBuiltWithoutSlabs()
    {
        var levels = new[] { new TepLevelInfo("active", "Этаж_-02", -6, -2), new TepLevelInfo("active", "Этаж_-01", -3, -1) };
        var elements = new List<TepElementRecord>();
        var id = 1;
        foreach (IReadOnlyList<TepPoint2> strip in PolygonFactory.Ring(6, 0.2))
        {
            elements.Add(SnapshotFactory.Element("Стены", -2, TepElementKind.Wall, footprint: strip, elementId: id++, typeCode: "08.01.03"));
        }

        var context = new TepCalculationContext(PolygonFactory.Snapshot(levels, elements), Settings(), Array.Empty<string>());
        TepFloorContour contour = context.Geometry.GetContour(-2);

        await Assert.That(contour.HasValue).IsTrue();
        await Assert.That(contour.Source).IsEqualTo(TepContourSource.Walls);
        await Assert.That(Math.Round(contour.AreaSquareMeters, 2)).IsEqualTo(36d);
        await Assert.That(Math.Round(contour.PerimeterMeters, 2)).IsEqualTo(24d);
    }
}

public sealed class ContourMethodTests
{
    private static TepReport Calculate(TepModelSnapshot snapshot, TepSettings? settings = null)
    {
        return new TepCalculator().Calculate(snapshot, settings ?? new TepSettings());
    }

    [Test]
    public async Task Calculate_BuildingFootprint_UsesPlinthContourArea()
    {
        TepReport report = Calculate(TepFloorGeometryTests.Model());

        TepPositionResult result = report.Find("area-building-footprint")!;
        await Assert.That(result.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(result.Result.Value!.Value, 2)).IsEqualTo(100d);
        await Assert.That(result.Result.DemonstrableFloors).IsEquivalentTo(new[] { 1 });
        await Assert.That(report.FindFloorContour(1)).IsNotNull();
        await Assert.That(report.FindFloorContour(1)!.OuterContours.Count).IsGreaterThanOrEqualTo(1);
    }

    [Test]
    public async Task Calculate_AboveGroundArea_IsSumOfFloors()
    {
        TepReport report = Calculate(TepFloorGeometryTests.Model());

        TepPositionResult result = report.Find("area-above-ground")!;
        await Assert.That(result.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(result.Result.Value!.Value, 2)).IsEqualTo(215d);
        await Assert.That(result.Result.DemonstrableFloors.Count).IsEqualTo(3);
    }

    [Test]
    public async Task Calculate_AboveGroundArea_CountsOnlySlabsNotWalls()
    {
        // Плита этажа 1 — 10×10 (100 м²), фасадные стены вынесены наружу на 1 м по всему периметру:
        // контур ГНС с ними — 140 м², а площадь перекрытий — 100 м². Позиция 4 суммирует только плиты.
        var levels = new[] { new TepLevelInfo("active", "Этаж_01", 0, 1), new TepLevelInfo("active", "Этаж_02", 3, 2) };
        var elements = new List<TepElementRecord>
        {
            SnapshotFactory.Element("Перекрытия", 1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 10, 10), elementId: 1),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(0, -1, 10, 1), elementId: 2, typeCode: "11.01.01"),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(0, 10, 10, 1), elementId: 3, typeCode: "11.01.01"),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(-1, 0, 1, 10), elementId: 4, typeCode: "11.01.01"),
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, footprint: PolygonFactory.Rect(10, 0, 1, 10), elementId: 5, typeCode: "11.01.01"),
            SnapshotFactory.Element("Перекрытия", 2, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 5, 5), elementId: 6)
        };
        var snapshot = PolygonFactory.Snapshot(levels, elements);
        var context = new TepCalculationContext(snapshot, new TepSettings(), Array.Empty<string>());

        await Assert.That(Math.Round(context.Geometry.GetContour(1).AreaSquareMeters, 2)).IsEqualTo(140d);
        await Assert.That(Math.Round(context.Geometry.GetContour(1).PlatesAreaSquareMeters, 2)).IsEqualTo(100d);

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());
        await Assert.That(Math.Round(report.Find("area-above-ground")!.Result.Value!.Value, 2)).IsEqualTo(125d);
    }

    [Test]
    public async Task Calculate_UndergroundArea_CountsOnlySlabsNotWalls()
    {
        // Этаж -1: плита 8×8 (64 м²) и стены КР наружу — площадь перекрытий 64 м², контур больше.
        var levels = new[] { new TepLevelInfo("active", "Этаж_-01", -3, -1) };
        var elements = new List<TepElementRecord>
        {
            SnapshotFactory.Element("Перекрытия", -1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 8, 8), elementId: 1),
            SnapshotFactory.Element("Стены", -1, TepElementKind.Wall, footprint: PolygonFactory.Rect(0, -1, 8, 1), elementId: 2, typeCode: "08.01.03"),
            SnapshotFactory.Element("Стены", -1, TepElementKind.Wall, footprint: PolygonFactory.Rect(0, 8, 8, 1), elementId: 3, typeCode: "08.01.03")
        };
        var snapshot = PolygonFactory.Snapshot(levels, elements);

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        await Assert.That(Math.Round(report.Find("area-underground")!.Result.Value!.Value, 2)).IsEqualTo(64d);
    }

    [Test]
    public async Task Calculate_UndergroundArea_UsesUndergroundFloor()
    {
        TepReport report = Calculate(TepFloorGeometryTests.Model());

        TepPositionResult level = report.Find("area-underground-level")!;
        TepPositionResult sum = report.Find("area-underground")!;
        await Assert.That(Math.Round(level.Result.Value!.Value, 2)).IsEqualTo(64d);
        await Assert.That(Math.Round(sum.Result.Value!.Value, 2)).IsEqualTo(64d);
    }

    [Test]
    public async Task Calculate_UndergroundLevelArea_UsesKrPlateNotContour()
    {
        // Этаж -1: плита КР 8×8 (64 м²) и стены КР наружу — контур ГНС больше, а позиция 2 берёт
        // площадь плиты перекрытия КР (как позиции 13/14), а не контура.
        var levels = new[] { new TepLevelInfo("active", "Этаж_-01", -3, -1) };
        var elements = new List<TepElementRecord>
        {
            SnapshotFactory.Element("Перекрытия", -1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 8, 8),
                elementId: 100014, typeCode: "08.01.07", area: 64, levelName: "Этаж_-01"),
            SnapshotFactory.Element("Стены", -1, TepElementKind.Wall, footprint: PolygonFactory.Rect(0, -1, 8, 1), elementId: 2, typeCode: "08.01.03"),
            SnapshotFactory.Element("Стены", -1, TepElementKind.Wall, footprint: PolygonFactory.Rect(0, 8, 8, 1), elementId: 3, typeCode: "08.01.03")
        };
        var snapshot = PolygonFactory.Snapshot(levels, elements);

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult result = report.Find("area-underground-level")!;
        await Assert.That(result.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(result.Result.Value!.Value, 2)).IsEqualTo(64d);
    }

    [Test]
    public async Task Calculate_Perimeters_UseContourLength()
    {
        TepReport report = Calculate(TepFloorGeometryTests.Model());

        await Assert.That(Math.Round(report.Find("perimeter-above-ground")!.Result.Value!.Value, 2)).IsEqualTo(40d);
        await Assert.That(Math.Round(report.Find("perimeter-underground")!.Result.Value!.Value, 2)).IsEqualTo(32d);
    }

    [Test]
    public async Task Calculate_SurfaceArea_IsPerimeterTimesHeight()
    {
        // Позиция 12 по умолчанию считает поверхность по стенам, построенным по плитам КР; здесь
        // проверяется альтернативный контурный метод — он выбирается явно в настройках.
        var settings = new TepSettings();
        settings.MethodByPosition["surface-area-above"] = TepPositionCatalog.MethodIds.SurfaceAreaAbove;
        TepReport report = Calculate(TepFloorGeometryTests.Model(), settings);

        // Этаж 1: 40 × 3 = 120, этаж 2: 38 × 3 = 114, этаж 3: 20 × 3 = 60.
        TepPositionResult result = report.Find("surface-area-above")!;
        await Assert.That(result.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(result.Result.Value!.Value, 2)).IsEqualTo(294d);
    }

    [Test]
    public async Task Calculate_Volumes_AreAreaTimesHeight()
    {
        // Позиции 13/14 по умолчанию суммируют объёмы плит КР этажей; здесь проверяется
        // альтернативный контурный метод — он выбирается явно в настройках.
        var settings = new TepSettings();
        settings.MethodByPosition["volume-above-ground"] = TepPositionCatalog.MethodIds.VolumeAbove;
        settings.MethodByPosition["volume-underground"] = TepPositionCatalog.MethodIds.VolumeUnderground;
        TepReport report = Calculate(TepFloorGeometryTests.Model(), settings);

        // Этаж 1: 100 × 3, этаж 2: 90 × 3, этаж 3: 25 × 3; подземный этаж -1: 64 × 3.
        await Assert.That(Math.Round(report.Find("volume-above-ground")!.Result.Value!.Value, 2)).IsEqualTo(645d);
        await Assert.That(Math.Round(report.Find("volume-underground")!.Result.Value!.Value, 2)).IsEqualTo(192d);
    }

    [Test]
    public async Task Calculate_PartHeights_UseConcreteTopAndFoundationBottom()
    {
        TepReport report = Calculate(TepFloorGeometryTests.Model());

        TepPositionResult above = report.Find("height-above-ground-part")!;
        TepPositionResult underground = report.Find("height-underground-part")!;
        await Assert.That(above.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(above.Result.Value!.Value, 2)).IsEqualTo(10d);
        await Assert.That(underground.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(underground.Result.Value!.Value, 2)).IsEqualTo(12d);
    }

    [Test]
    public async Task Calculate_FoundationSlabArea_SumsSlabAreasByTypeCode()
    {
        TepReport report = Calculate(TepFloorGeometryTests.Model());

        TepPositionResult result = report.Find("area-foundation-slab")!;
        await Assert.That(result.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(result.Result.Value!.Value, 2)).IsEqualTo(150d);
    }

    [Test]
    public async Task Calculate_NoGeometry_ReportsNoDataWithTrace()
    {
        var snapshot = SnapshotFactory.Create();
        TepReport report = Calculate(snapshot);

        foreach (string positionId in new[] { "area-building-footprint", "surface-area-above", "volume-underground" })
        {
            TepPositionResult result = report.Find(positionId)!;
            await Assert.That(result.Result.Status).IsEqualTo(TepResultStatus.NoData);
            await Assert.That(result.Result.Trace.Sections.Count).IsGreaterThan(0);
        }
    }
}

public sealed class TepSettingsTests
{
    [Test]
    public async Task Normalize_FillsWallCodeDefaults()
    {
        var settings = new TepSettings
        {
            UndergroundWallTypeCodes = null!,
            AboveGroundWallTypeCodes = null!
        };

        settings.Normalize();

        await Assert.That(settings.UndergroundWallTypeCodes).IsEquivalentTo(new[] { "08.01.03" });
        await Assert.That(settings.AboveGroundWallTypeCodes).IsEquivalentTo(new[] { "11.0" });
    }

    [Test]
    public async Task Clone_CopiesWallCodeLists()
    {
        var settings = new TepSettings();
        TepSettings clone = settings.Clone();

        clone.UndergroundWallTypeCodes.Add("08.01.04");

        await Assert.That(settings.UndergroundWallTypeCodes).IsEquivalentTo(new[] { "08.01.03" });
        await Assert.That(settings.AboveGroundWallTypeCodes).IsEquivalentTo(new[] { "11.0" });
    }
}
