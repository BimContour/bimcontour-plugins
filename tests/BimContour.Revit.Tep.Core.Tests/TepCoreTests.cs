using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

internal static class SnapshotFactory
{
    public static TepModelSnapshot Create(
        IReadOnlyList<TepLevelInfo>? levels = null,
        IReadOnlyList<TepElementRecord>? elements = null,
        IReadOnlyList<TepDocumentInfo>? documents = null,
        TepPlinthPerimeterMeasure? plinthPerimeter = null,
        IReadOnlyList<TepPlinthPerimeterMeasure>? slabPerimeters = null,
        IReadOnlyList<TepFloorVolumeMeasure>? slabVolumes = null,
        TepPlinthPerimeterMeasure? undergroundPerimeter = null)
    {
        return new TepModelSnapshot(
            documents ?? new[] { new TepDocumentInfo("active", "Активная модель", "C:\\model.rvt", false, null) },
            levels ?? new List<TepLevelInfo>(),
            elements ?? new List<TepElementRecord>(),
            plinthPerimeter,
            slabPerimeters,
            slabVolumes,
            undergroundPerimeter);
    }

    public static TepElementRecord Element(
        string category,
        int? floor,
        TepElementKind kind = TepElementKind.Other,
        double? minZ = null,
        double? maxZ = null,
        string documentKey = "active",
        long elementId = 1,
        string? typeCode = null,
        bool? underground = null,
        double? area = null,
        IReadOnlyList<TepPoint2>? footprint = null,
        string? corpus = null,
        string? levelName = "Уровень")
    {
        return new TepElementRecord(
            documentKey, elementId, category, kind, "Тип", "Семейство", typeCode, floor, underground,
            levelName, minZ, maxZ, area, null, footprint, corpus);
    }

    public static TepLevelInfo Level(int floor, double elevation, string name = "")
    {
        return new TepLevelInfo("active", string.IsNullOrEmpty(name) ? "Этаж_" + floor : name, elevation, floor);
    }
}

public sealed class FloorNumberParserTests
{
    [Test]
    public async Task ParseParameterValue_ReadsIntegerFloorNumbers()
    {
        await Assert.That(FloorNumberParser.ParseParameterValue("1")).IsEqualTo(1);
        await Assert.That(FloorNumberParser.ParseParameterValue("-2")).IsEqualTo(-2);
        await Assert.That(FloorNumberParser.ParseParameterValue(" -02 ")).IsEqualTo(-2);
        await Assert.That(FloorNumberParser.ParseParameterValue("3 этаж")).IsEqualTo(3);
    }

    [Test]
    public async Task ParseParameterValue_ReturnsNullForEmptyOrText()
    {
        await Assert.That(FloorNumberParser.ParseParameterValue("")).IsNull();
        await Assert.That(FloorNumberParser.ParseParameterValue(null)).IsNull();
        await Assert.That(FloorNumberParser.ParseParameterValue("технический")).IsNull();
    }

    [Test]
    public async Task ParseLevelName_ReadsFloorFromLevelNames()
    {
        await Assert.That(FloorNumberParser.ParseLevelName("Этаж_01_0.000")).IsEqualTo(1);
        await Assert.That(FloorNumberParser.ParseLevelName("Этаж _-02")).IsEqualTo(-2);
        await Assert.That(FloorNumberParser.ParseLevelName("Этаж 3")).IsEqualTo(3);
        await Assert.That(FloorNumberParser.ParseLevelName("Кровля")).IsNull();
    }

    [Test]
    public async Task ParseLevelName_ReadsFloorNumberButNotElevation()
    {
        // Имена уровней проекта МОЛД: номер этажа стоит до слова «этаж», а отметка после него —
        // «13 Этаж_+48.900» → 13, «04 Этаж_+13.800» → 4. Отметка с дробной частью номером не
        // считается: «Этаж_+48.900» → null, а «01.1_Этаж_1.800» — не целый этаж.
        await Assert.That(FloorNumberParser.ParseLevelName("04 Этаж_+13.800")).IsEqualTo(4);
        await Assert.That(FloorNumberParser.ParseLevelName("13 Этаж_+48.900")).IsEqualTo(13);
        await Assert.That(FloorNumberParser.ParseLevelName("01 Этаж_+0.000")).IsEqualTo(1);
        await Assert.That(FloorNumberParser.ParseLevelName("01.1_Этаж_1.800_Марш лестницы")).IsNull();
        await Assert.That(FloorNumberParser.ParseLevelName("Этаж_+48.900")).IsNull();
        await Assert.That(FloorNumberParser.ParseLevelName("Парапет_+95.900")).IsNull();
        await Assert.That(FloorNumberParser.ParseLevelName("Этаж_-1_-5.400")).IsEqualTo(-1);
    }
}

public sealed class FloorCountMethodTests
{
    [Test]
    public async Task Calculate_CountsDistinctAboveAndUndergroundFloors()
    {
        var snapshot = SnapshotFactory.Create(
            elements: new[]
            {
                SnapshotFactory.Element("Стены", 1), SnapshotFactory.Element("Стены", 1, elementId: 2),
                SnapshotFactory.Element("Стены", 2), SnapshotFactory.Element("Стены", -1),
                SnapshotFactory.Element("Стены", -2)
            });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        TepPositionResult above = report.Find("floor-count-above")!;
        TepPositionResult underground = report.Find("floor-count-underground")!;
        await Assert.That(above.Result.Value).IsEqualTo(2d);
        await Assert.That(underground.Result.Value).IsEqualTo(2d);
        await Assert.That(above.Result.Trace.Sections.Count).IsGreaterThan(0);
    }

    [Test]
    public async Task Calculate_WithoutFloorParameter_ReportsNoDataAndKeepsTrace()
    {
        var snapshot = SnapshotFactory.Create(elements: new[] { SnapshotFactory.Element("Стены", null) });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        TepPositionResult above = report.Find("floor-count-above")!;
        await Assert.That(above.Result.Status).IsEqualTo(TepResultStatus.NoData);
        await Assert.That(above.Result.Value).IsNull();
        await Assert.That(above.Result.Trace.Sections.Count).IsGreaterThan(0);
    }
}

public sealed class FloorHeightMethodTests
{
    [Test]
    public async Task Calculate_WithoutSlabs_UsesLevelElevationDifference()
    {
        var levels = new[]
        {
            SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 5.25), SnapshotFactory.Level(3, 9.9)
        };
        var snapshot = SnapshotFactory.Create(
            levels: levels,
            elements: new[]
            {
                // Верхний этаж без вышележащего уровня: верхняя граница берётся по геометрии конструкций.
                SnapshotFactory.Element("Крыши", 3, TepElementKind.Roof, maxZ: 12.9)
            });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        await Assert.That(report.Find("floor-height-1")!.Result.Value).IsEqualTo(5.25d);
        await Assert.That(report.Find("floor-height-2")!.Result.Value).IsEqualTo(4.65d);
        await Assert.That(report.Find("floor-height-3")!.Result.Value).IsEqualTo(3.0d);
    }

    [Test]
    public async Task Calculate_MinusOne_UsesGroundFloorElevation()
    {
        var levels = new[]
        {
            SnapshotFactory.Level(-2, -9.75), SnapshotFactory.Level(-1, -5.4), SnapshotFactory.Level(1, 0)
        };
        var snapshot = SnapshotFactory.Create(levels: levels);
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        await Assert.That(report.Find("floor-height-minus1")!.Result.Value).IsEqualTo(5.4d);
        await Assert.That(report.Find("floor-height-minus2")!.Result.Value).IsEqualTo(4.35d);
    }

    [Test]
    public async Task Calculate_MissingFloor_ReturnsNoData()
    {
        var snapshot = SnapshotFactory.Create(levels: new[] { SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 3) });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        TepPositionResult missing = report.Find("floor-height-6")!;
        await Assert.That(missing.Result.Status).IsEqualTo(TepResultStatus.NoData);
    }
}

/// <summary>
///     Высота этажа по методике: низ перекрытия КР следующего этажа − верх перекрытия КР этого этажа − 0,150 м;
///     из нескольких плит этажа берётся наибольшая по площади.
/// </summary>
public sealed class SlabFloorHeightTests
{
    private static TepElementRecord Slab(int floor, double minZ, double maxZ, double area, long id, string? typeCode = "08.01.07")
    {
        return SnapshotFactory.Element(
            "Перекрытия", floor, TepElementKind.Floor, minZ: minZ, maxZ: maxZ, elementId: id, typeCode: typeCode, area: area);
    }

    private static double? Value(TepReport report, string positionId) =>
        report.Find(positionId)!.Result.Value;

    [Test]
    public async Task Calculate_UsesNextSlabBottomMinusCurrentSlabTopMinus015()
    {
        var levels = new[] { SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 5.25) };
        var snapshot = SnapshotFactory.Create(
            levels: levels,
            elements: new[] { Slab(1, -0.25, 0, 1000, 1), Slab(2, 5.0, 5.25, 1000, 2), Slab(3, 9.65, 9.9, 1000, 3) });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        // 1-й этаж: 5,00 (низ перекрытия 2-го) − 0,00 (верх перекрытия 1-го) − 0,150 = 4,85.
        // 2-й этаж: 9,65 − 5,25 − 0,150 = 4,25.
        await Assert.That(Math.Round(Value(report, "floor-height-1")!.Value, 2)).IsEqualTo(4.85d);
        await Assert.That(Math.Round(Value(report, "floor-height-2")!.Value, 2)).IsEqualTo(4.25d);
        await Assert.That(report.Find("floor-height-1")!.Result.Note).IsNull();
        await Assert.That(report.Find("floor-height-1")!.Result.Trace.Sections.Any(section => section.Title == "Перекрытия КР по этажам")).IsTrue();
    }

    [Test]
    public async Task Calculate_PicksLargestSlabOnFloor()
    {
        var levels = new[] { SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 5.25) };
        var snapshot = SnapshotFactory.Create(
            levels: levels,
            elements: new[]
            {
                Slab(1, -0.25, 0, 1000, 1),
                Slab(2, 5.0, 5.25, 2000, 2),
                // Мелкая плита того же этажа дала бы 4,00 − 0,00 − 0,150 = 3,85 — она не должна выбираться.
                Slab(2, 4.0, 4.2, 10, 3)
            });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        await Assert.That(Math.Round(Value(report, "floor-height-1")!.Value, 2)).IsEqualTo(4.85d);
    }

    [Test]
    public async Task Calculate_IgnoresSlabsWithOtherTypeCode()
    {
        var levels = new[] { SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 5.25) };
        var snapshot = SnapshotFactory.Create(
            levels: levels,
            elements: new[] { Slab(2, 5.0, 5.25, 1000, 1, typeCode: "999") });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        // Плита с чужим кодом не участвует: высота по разнице отметок уровней 5,25 − 0,00.
        await Assert.That(Math.Round(Value(report, "floor-height-1")!.Value, 2)).IsEqualTo(5.25d);
        await Assert.That(report.Find("floor-height-1")!.Result.Note).IsNotNull();
    }

    [Test]
    public async Task Calculate_MinusOne_UsesSlabsAcrossZero()
    {
        var levels = new[] { SnapshotFactory.Level(-1, -5.4), SnapshotFactory.Level(1, 0) };
        var snapshot = SnapshotFactory.Create(
            levels: levels,
            elements: new[] { Slab(-1, -5.65, -5.4, 1000, 1), Slab(1, -0.25, 0, 1000, 2) });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        // Для -1 этажа вышележащий — 1-й: −0,25 − (−5,40) − 0,150 = 5,00.
        await Assert.That(Math.Round(Value(report, "floor-height-minus1")!.Value, 2)).IsEqualTo(5.0d);
    }

    [Test]
    public async Task Calculate_UsesSlabs_WhenFloorHasNoLevelElevation()
    {
        // Уровни не читаются, но этажи есть по параметру элементов — высоту дают только перекрытия КР.
        var snapshot = SnapshotFactory.Create(
            elements: new[] { Slab(1, -0.25, 0, 1000, 1), Slab(2, 5.0, 5.25, 1000, 2) });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        await Assert.That(Math.Round(Value(report, "floor-height-1")!.Value, 2)).IsEqualTo(4.85d);
    }

    [Test]
    public async Task Calculate_TypicalFloor_UsesSlabHeights()
    {
        var levels = new[]
        {
            SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 3.9), SnapshotFactory.Level(3, 7.8),
            SnapshotFactory.Level(4, 11.7), SnapshotFactory.Level(5, 15.6), SnapshotFactory.Level(6, 19.5)
        };
        var elements = new List<TepElementRecord>
        {
            Slab(1, -0.25, 0, 1000, 1), Slab(2, 3.65, 3.9, 1000, 2), Slab(3, 7.55, 7.8, 1000, 3),
            Slab(4, 11.45, 11.7, 1000, 4), Slab(5, 15.35, 15.6, 1000, 5)
        };
        var snapshot = SnapshotFactory.Create(levels: levels, elements: elements);
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        // Высоты 2…5 этажей по перекрытиям: 3,90 − 0,25 − 0,150 = 3,50; типовой — 3,50.
        await Assert.That(Math.Round(Value(report, "floor-height-2")!.Value, 2)).IsEqualTo(3.5d);
        await Assert.That(Math.Round(Value(report, "typical-floor-height")!.Value, 2)).IsEqualTo(3.5d);
    }
}

public sealed class TypicalFloorHeightMethodTests
{
    [Test]
    public async Task Calculate_PicksMostFrequentAboveGroundHeight()
    {
        var levels = new[]
        {
            SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 6), SnapshotFactory.Level(3, 9.9),
            SnapshotFactory.Level(4, 13.8), SnapshotFactory.Level(5, 17.7), SnapshotFactory.Level(6, 21.6),
            SnapshotFactory.Level(7, 25.5)
        };
        var snapshot = SnapshotFactory.Create(levels: levels);
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        TepPositionResult typical = report.Find("typical-floor-height")!;
        await Assert.That(typical.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(typical.Result.Value).IsEqualTo(3.9d);
    }
}

public sealed class ParkingCountMethodTests
{
    [Test]
    public async Task Calculate_CountsParkingOnEachFloor()
    {
        var snapshot = SnapshotFactory.Create(
            elements: new[]
            {
                SnapshotFactory.Element("Парковка", -1, TepElementKind.Parking),
                SnapshotFactory.Element("Парковка", -1, TepElementKind.Parking, elementId: 2),
                SnapshotFactory.Element("Парковка", -2, TepElementKind.Parking, elementId: 3)
            });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        await Assert.That(report.Find("parking-minus1")!.Result.Value).IsEqualTo(2d);
        await Assert.That(report.Find("parking-minus2")!.Result.Value).IsEqualTo(1d);
        await Assert.That(report.Find("parking-minus3")!.Result.Value).IsEqualTo(0d);
    }

    [Test]
    public async Task Calculate_ShowsNotCountedFloorsInTrace()
    {
        // Позиции 15–17 считают только −1/−2/−3; остальные этажи должны попасть в раздел
        // «Не входят в позиции», чтобы сводка «все элементы категории» не читалась как
        // «машиноместа = все парковки».
        var elements = new List<TepElementRecord>
        {
            SnapshotFactory.Element("Парковка", -1, TepElementKind.Parking),
            SnapshotFactory.Element("Парковка", -1, TepElementKind.Parking, elementId: 2),
            SnapshotFactory.Element("Парковка", -2, TepElementKind.Parking, elementId: 3)
        };
        for (var index = 0; index < 14; index++)
        {
            elements.Add(SnapshotFactory.Element("Парковка", 1, TepElementKind.Parking, elementId: 100 + index));
        }

        TepReport report = new TepCalculator().Calculate(SnapshotFactory.Create(elements: elements), new TepSettings());

        await Assert.That(report.Find("parking-minus1")!.Result.Value).IsEqualTo(2d);
        await Assert.That(report.Find("parking-minus2")!.Result.Value).IsEqualTo(1d);
        TepTrace trace = report.Find("parking-minus1")!.Result.Trace;
        TepTraceSection section = trace.Sections.First(item => item.Title == "Не входят в позиции");
        await Assert.That(section.Rows.Count).IsEqualTo(1);
        await Assert.That(section.Rows[0][0]).IsEqualTo("1");
        await Assert.That(section.Rows[0][1]).IsEqualTo("14");
        await Assert.That(section.Note!).Contains("Всего элементов категории «Парковка»: 17");
    }

    [Test]
    public async Task Calculate_WithoutParkingCategory_ReturnsNoData()
    {
        var snapshot = SnapshotFactory.Create(elements: new[] { SnapshotFactory.Element("Стены", -1) });
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(snapshot, new TepSettings());

        await Assert.That(report.Find("parking-minus1")!.Result.Status).IsEqualTo(TepResultStatus.NoData);
    }
}

public sealed class TepCalculatorTests
{
    [Test]
    public async Task Calculate_ReturnsAllCatalogPositionsInOrder()
    {
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(SnapshotFactory.Create(), new TepSettings());

        await Assert.That(report.Positions.Count).IsEqualTo(TepPositionCatalog.All.Count);
        await Assert.That(report.Positions[0].Position.Id).IsEqualTo(TepPositionCatalog.All[0].Id);
    }

    [Test]
    public async Task Calculate_EveryCatalogPositionHasImplementedMethod()
    {
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(SnapshotFactory.Create(), new TepSettings());

        foreach (TepPositionResult position in report.Positions)
        {
            await Assert.That(position.Result.Status).IsNotEqualTo(TepResultStatus.NotImplemented);
        }
    }

    [Test]
    public async Task Calculate_PositionFilteredByMethodSelection()
    {
        var settings = new TepSettings();
        settings.MethodByPosition["floor-count-above"] = "unknown-method";
        var calculator = new TepCalculator();
        var snapshot = SnapshotFactory.Create(elements: new[] { SnapshotFactory.Element("Стены", 1) });

        TepReport report = calculator.Calculate(snapshot, settings);

        TepPositionResult above = report.Find("floor-count-above")!;
        await Assert.That(above.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.FloorCountAbove);
        await Assert.That(above.Result.Value).IsEqualTo(1d);
    }

    [Test]
    public async Task Calculate_LinkedDocumentElementsParticipate()
    {
        var documents = new[]
        {
            new TepDocumentInfo("active", "Активная", "C:\\a.rvt", false, null),
            new TepDocumentInfo("link", "Связь", "C:\\b.rvt", true, "Корпус 1")
        };
        var elements = new[]
        {
            SnapshotFactory.Element("Стены", 1, elementId: 1),
            SnapshotFactory.Element("Стены", -1, documentKey: "link", elementId: 2)
        };
        var calculator = new TepCalculator();

        TepReport report = calculator.Calculate(SnapshotFactory.Create(elements: elements, documents: documents), new TepSettings());

        await Assert.That(report.Find("floor-count-above")!.Result.Value).IsEqualTo(1d);
        await Assert.That(report.Find("floor-count-underground")!.Result.Value).IsEqualTo(1d);
    }
}
