using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>Площадь пересечения двух контуров в плане — признак перекрывающихся плит.</summary>
public sealed class TepContourOverlapTests
{
    [Test]
    public async Task Overlap_OverlappingRectangles_ReturnsSharedArea()
    {
        double overlap = TepContourUnion.OverlapAreaSquareMeters(
            PolygonFactory.Rect(0, 0, 10, 10),
            PolygonFactory.Rect(5, 5, 10, 10));

        await Assert.That(Math.Round(overlap, 3)).IsEqualTo(25d);
    }

    [Test]
    public async Task Overlap_TouchingRectangles_ReturnsZero()
    {
        double overlap = TepContourUnion.OverlapAreaSquareMeters(
            PolygonFactory.Rect(0, 0, 10, 10),
            PolygonFactory.Rect(10, 0, 6, 8));

        await Assert.That(overlap).IsEqualTo(0d);
    }

    [Test]
    public async Task Overlap_IdenticalPolygons_ReturnsPolygonArea()
    {
        IReadOnlyList<TepPoint2> rectangle = PolygonFactory.Rect(0, 0, 10, 10);

        double overlap = TepContourUnion.OverlapAreaSquareMeters(rectangle, rectangle);

        await Assert.That(Math.Round(overlap, 3)).IsEqualTo(100d);
    }

    [Test]
    public async Task Overlap_DegenerateInput_ReturnsZero()
    {
        var segment = new[] { new TepPoint2(0, 0), new TepPoint2(1, 1) };

        double overlap = TepContourUnion.OverlapAreaSquareMeters(segment, PolygonFactory.Rect(0, 0, 10, 10));

        await Assert.That(overlap).IsEqualTo(0d);
    }
}

/// <summary>
///     Выбор плиты КР этажа: одиночная плита — наибольшая по площади; плиты той же отметки верха,
///     стоящие вплотную/с малым зазором и образующие один контур, объединяются в плиту этажа;
///     перекрывающиеся в плане плиты (утолщения) не объединяются.
/// </summary>
public sealed class TepSlabPlateSelectorTests
{
    private static TepSettings Settings(double gapClosingMeters = 0) =>
        new() { ContourGapClosingMeters = gapClosingMeters };

    [Test]
    public async Task Select_UndergroundFloor_MergesDisjointZonesAtDifferentTops()
    {
        // Плиты разных зон с разными отметками верха стоят рядом и не перекрываются — площадь
        // и периметр плиты этажа должны учитывать обе зоны.
        TepModelSnapshot snapshot = SnapshotFactory.Create(elements: new[]
        {
            Slab(890939, 4927.56, PolygonFactory.Rect(0, 0, 70, 70), floor: -1, topZ: -1.50),
            Slab(1171030, 4900.00, PolygonFactory.Rect(70.2, 0, 70, 70), floor: -1, topZ: -1.05,
                levelName: "01 Этаж_+0.000")
        });

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { -1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        TepSlabPlate plate = plates[0];
        await Assert.That(plate.IsMerged).IsTrue();
        await Assert.That(plate.Members.Count).IsEqualTo(2);
        await Assert.That(Math.Round(plate.AreaSquareMeters, 2)).IsEqualTo(9827.56d);
        await Assert.That(plate.OuterContours.Count).IsEqualTo(2);
        await Assert.That(plate.PerimeterMeters).IsGreaterThan(0d);
    }

    [Test]
    public async Task Select_LowestUndergroundFloor_PrefersFoundationPlateOverMisplacedFloorSlab()
    {
        // На нижнем подземном этаже есть мелкая плита КР с завышенным верхом и три фундаментные
        // плиты в категории «Перекрытия». Плитой этажа должна стать фундаментная плита.
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: new[] { SnapshotFactory.Level(-2, -5.4, "-02 Этаж_-5.400") },
            elements: new[]
            {
                Slab(100016, 15.27, PolygonFactory.Rect(0, 0, 4, 4), floor: -2, topZ: -1.50,
                    levelName: "-02 Этаж_-5.400"),
                FoundationSlab(891863, 5646.07, PolygonFactory.Rect(10, 0, 60, 60), topZ: -5.55),
                FoundationSlab(1171802, 113.23, PolygonFactory.Rect(70, 0, 2, 56), topZ: -5.55),
                FoundationSlab(1337860, 4168.35, PolygonFactory.Rect(0, 60, 52, 60), topZ: -5.10)
            });

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { -2, -1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        TepSlabPlate plate = plates[0];
        await Assert.That(plate.FloorNumber).IsEqualTo(-2);
        await Assert.That(plate.IsMerged).IsTrue();
        await Assert.That(plate.Members.Select(member => member.ElementId))
            .IsEquivalentTo(new long[] { 891863, 1171802, 1337860 });
        await Assert.That(Math.Round(plate.AreaSquareMeters, 2)).IsEqualTo(9927.65d);
        await Assert.That(plate.TopZMeters).IsEqualTo(-5.55d);
    }

    [Test]
    public async Task Select_NonLowestUndergroundFloor_KeepsFloorPlateFirst()
    {
        // На −1 плита КР есть — ФП с кодом 08.01.01 на этом этаже плитой этажа не становится.
        TepModelSnapshot snapshot = SnapshotFactory.Create(elements: new[]
        {
            FoundationSlab(1, 4000, PolygonFactory.Rect(0, 0, 63, 63), topZ: -5.55, floor: -1,
                levelName: "-01 Этаж_-1.350"),
            Slab(2, 4932.06, PolygonFactory.Rect(0, 0, 70, 70), floor: -1, topZ: -1.50)
        });

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { -2, -1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        await Assert.That(plates[0].FloorNumber).IsEqualTo(-1);
        await Assert.That(plates[0].Anchor.ElementId).IsEqualTo(2L);
    }

    private static TepElementRecord FoundationSlab(
        long elementId,
        double area,
        IReadOnlyList<TepPoint2>? footprint,
        double topZ,
        int floor = -2,
        string levelName = "-02 Этаж_-5.400") =>
        new(
            "active",
            elementId,
            "Перекрытия",
            TepElementKind.Floor,
            "Demo_Перекрытие_Плита_Бетон_1000",
            "Demo_КР",
            "08.01.01",
            floor,
            true,
            levelName,
            topZ - 1.0,
            topZ,
            area,
            null,
            footprint,
            null);

    private static TepElementRecord Slab(
        long elementId,
        double area,
        IReadOnlyList<TepPoint2>? footprint,
        string? levelName = "Этаж_01",
        double? topZ = -0.15,
        string? typeCode = "08.01.07",
        int floor = 1)
    {
        return new TepElementRecord(
            "active",
            elementId,
            "Перекрытия",
            TepElementKind.Floor,
            "КР_Перекрытие_220",
            "КР",
            typeCode,
            floor,
            false,
            levelName,
            null,
            topZ,
            area,
            null,
            footprint,
            null);
    }

    private static TepModelSnapshot Snapshot(params TepElementRecord[] slabs) =>
        SnapshotFactory.Create(elements: slabs);

    [Test]
    public async Task Select_TwoTouchingSlabs_MergesIntoOnePlate()
    {
        TepModelSnapshot snapshot = Snapshot(
            Slab(100012, 100, PolygonFactory.Rect(0, 0, 10, 10)),
            Slab(100013, 48, PolygonFactory.Rect(10, 0, 6, 8)));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        TepSlabPlate plate = plates[0];
        await Assert.That(plate.IsMerged).IsTrue();
        await Assert.That(plate.FloorNumber).IsEqualTo(1);
        await Assert.That(plate.Anchor.ElementId).IsEqualTo(100012L);
        await Assert.That(plate.Members.Select(member => member.ElementId))
            .IsEquivalentTo(new long[] { 100012, 100013 });
        await Assert.That(Math.Round(plate.AreaSquareMeters, 3)).IsEqualTo(148d);
        // Периметр объединения: 16 (низ) + 8 (правый) + 6 + 2 + 10 (верх) + 10 (левый) = 52.
        await Assert.That(Math.Round(plate.PerimeterMeters, 3)).IsEqualTo(52d);
        await Assert.That(plate.OuterContours.Count).IsEqualTo(1);
        await Assert.That(plate.TopZMeters).IsEqualTo(-0.15d);
        await Assert.That(plate.LevelName).IsEqualTo("Этаж_01");
    }

    [Test]
    public async Task Select_TouchingSlabs_MergesIntoOnePlate()
    {
        // Две плиты стоят вплотную на одной отметке верха.
        TepModelSnapshot snapshot = Snapshot(
            Slab(100012, 2407.488, PolygonFactory.Rect(0, 0, 60, 40)),
            Slab(100013, 89.678, PolygonFactory.Rect(60, 0, 10, 9)));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        await Assert.That(plates[0].IsMerged).IsTrue();
        await Assert.That(plates[0].Members.Select(member => member.ElementId))
            .IsEquivalentTo(new long[] { 100012, 100013 });
        await Assert.That(Math.Round(plates[0].AreaSquareMeters, 3)).IsEqualTo(2497.166d);
    }

    [Test]
    public async Task Select_OverlappingSlab_DoesNotMergeThickening()
    {
        // Вторая плита лежит на первой (локальное утолщение): объединение посчитало бы площадь дважды.
        TepModelSnapshot snapshot = Snapshot(
            Slab(1, 100, PolygonFactory.Rect(0, 0, 10, 10)),
            Slab(2, 16, PolygonFactory.Rect(5, 5, 4, 4)));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        TepSlabPlate plate = plates[0];
        await Assert.That(plate.IsMerged).IsFalse();
        await Assert.That(plate.Anchor.ElementId).IsEqualTo(1L);
        await Assert.That(plate.AreaSquareMeters).IsEqualTo(100d);
        await Assert.That(plate.PerimeterMeters).IsEqualTo(0d);
        await Assert.That(plate.Members.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Select_DifferentTopElevations_DoNotMerge()
    {
        TepModelSnapshot snapshot = Snapshot(
            Slab(1, 100, PolygonFactory.Rect(0, 0, 10, 10), topZ: -0.15),
            Slab(2, 48, PolygonFactory.Rect(10, 0, 6, 8), topZ: 0));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        await Assert.That(plates[0].IsMerged).IsFalse();
        await Assert.That(plates[0].AreaSquareMeters).IsEqualTo(100d);
    }

    [Test]
    public async Task Select_TopElevationWithinTolerance_Merges()
    {
        TepModelSnapshot snapshot = Snapshot(
            Slab(1, 100, PolygonFactory.Rect(0, 0, 10, 10), topZ: -0.15),
            Slab(2, 48, PolygonFactory.Rect(10, 0, 6, 8), topZ: -0.16));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates[0].IsMerged).IsTrue();
    }

    [Test]
    public async Task Select_SmallGap_MergesOnlyWithGapClosing()
    {
        // Зазор 0,04 м: без замыкания это два контура, радиус 0,05 м их склеивает.
        TepModelSnapshot snapshot = Snapshot(
            Slab(20, 100, PolygonFactory.Rect(0, 0, 10, 10)),
            Slab(15, 48, PolygonFactory.Rect(10.04, 0, 6, 8)));

        IReadOnlyList<TepSlabPlate> merged = TepSlabPlateSelector.Select(snapshot, Settings(0.05), new[] { 1 });
        IReadOnlyList<TepSlabPlate> raw = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(merged[0].IsMerged).IsTrue();
        // Участники идут по возрастанию id, основа — наибольшая плита.
        await Assert.That(merged[0].Members.Select(member => member.ElementId)).IsEquivalentTo(new long[] { 15, 20 });
        await Assert.That(merged[0].Anchor.ElementId).IsEqualTo(20L);
        await Assert.That(Math.Round(merged[0].AreaSquareMeters, 3)).IsEqualTo(148d);
        await Assert.That(raw[0].IsMerged).IsFalse();
    }

    [Test]
    public async Task Select_LargeGap_DoesNotMergeEvenWithGapClosing()
    {
        TepModelSnapshot snapshot = Snapshot(
            Slab(1, 100, PolygonFactory.Rect(0, 0, 10, 10)),
            Slab(2, 48, PolygonFactory.Rect(10.2, 0, 6, 8)));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(0.05), new[] { 1 });

        await Assert.That(plates[0].IsMerged).IsFalse();
        await Assert.That(plates[0].AreaSquareMeters).IsEqualTo(100d);
    }

    [Test]
    public async Task Select_TinyDistantSlab_IsNotMerged()
    {
        // 0,5 м² ниже порога площади контура (1 м²): в объединение такая плита не входит и плитой
        // этажа не считается, даже если лежит на той же отметке верха.
        TepModelSnapshot snapshot = Snapshot(
            Slab(1, 100, PolygonFactory.Rect(0, 0, 10, 10)),
            Slab(2, 0.5, PolygonFactory.Rect(50, 50, 1, 0.5)));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates[0].IsMerged).IsFalse();
        await Assert.That(plates[0].AreaSquareMeters).IsEqualTo(100d);
    }

    [Test]
    public async Task Select_SingleSlab_KeepsItsAreaAndContour()
    {
        TepModelSnapshot snapshot = Snapshot(Slab(7, 100, PolygonFactory.Rect(0, 0, 10, 10)));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        TepSlabPlate plate = plates[0];
        await Assert.That(plate.IsMerged).IsFalse();
        await Assert.That(plate.Anchor.ElementId).IsEqualTo(7L);
        await Assert.That(plate.AreaSquareMeters).IsEqualTo(100d);
        await Assert.That(plate.PerimeterMeters).IsEqualTo(0d);
        await Assert.That(plate.OuterContours.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Select_OtherTypeCodeOrFloor_IsIgnored()
    {
        TepModelSnapshot snapshot = Snapshot(
            Slab(1, 100, PolygonFactory.Rect(0, 0, 10, 10)),
            Slab(2, 48, PolygonFactory.Rect(10, 0, 6, 8), typeCode: "999"),
            Slab(3, 48, PolygonFactory.Rect(10, 0, 6, 8), levelName: "Этаж_02", floor: 2));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        await Assert.That(plates[0].Members.Select(member => member.ElementId)).IsEquivalentTo(new long[] { 1 });
        await Assert.That(plates[0].AreaSquareMeters).IsEqualTo(100d);
    }

    [Test]
    public async Task Select_FloorParameterMatch_IsEnoughWhenLevelNameDiffers()
    {
        // Этаж элемента берётся из параметра «Demo_Номер этажа» (его пишет LevelParameter по геометрии);
        // имя уровня — второй равноправный признак: плита с параметром 1 и именем «Этаж_02» относится
        // к 1-му этажу по параметру.
        TepModelSnapshot snapshot = Snapshot(Slab(1, 100, PolygonFactory.Rect(0, 0, 10, 10), levelName: "Этаж_02"));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        await Assert.That(plates[0].Anchor.ElementId).IsEqualTo(1L);
    }

    [Test]
    public async Task Select_PlateOnFloorLevel_WinsOverSmallPlateWithFloorParameter()
    {
        // Плита уровня 1-го этажа помечена параметром «-1»: её верх ниже 0,000. Параметром «1»
        // отмечена только небольшая лестничная площадка. Стену этажа 1 надо строить по плите
        // уровня 1-го этажа, а не по площадке. Оба признака (параметр и имя уровня) равноправны.
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: new[]
            {
                new TepLevelInfo("active", "01 Этаж_+0.000", 0, 1),
                new TepLevelInfo("active", "02 Этаж_+5.100", 5.1, 2)
            },
            elements: new[]
            {
                Slab(955564, 2257.58, PolygonFactory.Rect(0, 0, 70, 32),
                    levelName: "01 Этаж_+0.000", topZ: -0.45, floor: -1),
                Slab(7551391, 7.52, PolygonFactory.Rect(0, 0, 3, 2.5),
                    levelName: "01.1_Этаж_1.800_Марш лестницы", topZ: 1.8, floor: 1)
            });

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates.Count).IsEqualTo(1);
        await Assert.That(plates[0].Anchor.ElementId).IsEqualTo(955564L);
        await Assert.That(Math.Round(plates[0].AreaSquareMeters, 2)).IsEqualTo(2257.58d);
    }

    [Test]
    public async Task Select_FoundationSlabServesAsFloorPlate()
    {
        // У нижнего подземного этажа перекрытия КР может не быть — плитой этажа служит ФП (код 08.01.01).
        TepModelSnapshot snapshot = SnapshotFactory.Create(elements: new[]
        {
            new TepElementRecord(
                "active", 1264813, "Фундамент несущей конструкции", TepElementKind.FoundationSlab,
                "ФП_Жб", "ФП", "08.01.01", -2, true, "Этаж_-02", null, null, 4143.63, null,
                PolygonFactory.Rect(0, 0, 10, 10), null)
        });

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { -2 });

        await Assert.That(plates.Count).IsEqualTo(1);
        await Assert.That(plates[0].AreaSquareMeters).IsEqualTo(4143.63d);
    }

    [Test]
    public async Task Select_FloorWithoutSlabs_GivesNoPlate()
    {
        TepModelSnapshot snapshot = Snapshot(
            Slab(1, 100, PolygonFactory.Rect(0, 0, 10, 10), levelName: "Этаж_02", floor: 2));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Select_SlabWithoutFootprint_IsNotMerged()
    {
        TepModelSnapshot snapshot = Snapshot(
            Slab(1, 100, PolygonFactory.Rect(0, 0, 10, 10)),
            Slab(2, 48, null));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates[0].IsMerged).IsFalse();
        await Assert.That(plates[0].AreaSquareMeters).IsEqualTo(100d);
    }

    [Test]
    public async Task Select_AnchorIsLargestSlabRegardlessOfSnapshotOrder()
    {
        TepModelSnapshot snapshot = Snapshot(
            Slab(1, 16, PolygonFactory.Rect(5, 5, 4, 4)),
            Slab(2, 100, PolygonFactory.Rect(0, 0, 10, 10)));

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, Settings(), new[] { 1 });

        await Assert.That(plates[0].Anchor.ElementId).IsEqualTo(2L);
        await Assert.That(plates[0].AreaSquareMeters).IsEqualTo(100d);
    }
}
