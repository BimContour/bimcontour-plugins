using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Позиция 7 «Периметры ПЧ»: основной расчёт берёт измерение Revit-слоя (длина стены, построенной
///     по внешнему контуру плиты КР уровня ПЧ), а без измерения возвращается к контурному расчёту ГНС
///     со статусом «Предупреждение» — так же, как позиция 6 «Периметры НЧ».
/// </summary>
public sealed class UndergroundPerimeterMethodTests
{
    private static TepPlinthPerimeterMeasure Measure(double perimeter) =>
        new(
            documentKey: "active",
            elementIds: new long[] { 100014 },
            floorNumber: -1,
            levelName: "Этаж -1",
            areaSquareMeters: 4257.76,
            perimeterMeters: perimeter,
            createdElementIds: new long[] { 11, 12, 13, 14 },
            source: "плита КР",
            note: null,
            corpus: "Стилобат");

    [Test]
    public async Task Calculate_UsesMeasuredWallLength()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(undergroundPerimeter: Measure(572.65));

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult perimeter = report.Find("perimeter-underground")!;
        await Assert.That(Math.Round(perimeter.Result.Value!.Value, 2)).IsEqualTo(572.65d);
        await Assert.That(perimeter.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(perimeter.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.UndergroundPerimeterSlabWall);
        await Assert.That(perimeter.Result.Trace.Sections.Count).IsGreaterThan(1);
        await Assert.That(perimeter.Result.DemonstrableFloors.Count).IsEqualTo(1);
        await Assert.That(perimeter.Result.DemonstrableFloors[0]).IsEqualTo(-1);
    }

    [Test]
    public async Task Calculate_WithoutMeasure_FallsBackToContourWithWarning()
    {
        TepModelSnapshot model = TepFloorGeometryTests.Model();

        TepReport report = new TepCalculator().Calculate(model, new TepSettings());

        TepPositionResult perimeter = report.Find("perimeter-underground")!;
        await Assert.That(perimeter.Result.Status).IsEqualTo(TepResultStatus.Warning);
        await Assert.That(Math.Round(perimeter.Result.Value!.Value, 2)).IsEqualTo(32d);
        await Assert.That(perimeter.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.UndergroundPerimeterSlabWall);
        await Assert.That(perimeter.Result.Note!).Contains("Плита КР");
        await Assert.That(perimeter.Result.DemonstrableFloors[0]).IsEqualTo(-1);
    }

    [Test]
    public async Task Calculate_WithMeasureWithoutValue_ReportsNoDataOfFallback()
    {
        // Нулевая длина (стену построить не удалось): основной расчёт не срабатывает, контур ГНС
        // в пустом снимке тоже не строится — позиция остаётся без данных с объяснением.
        var measure = new TepPlinthPerimeterMeasure("active", new long[] { 1 }, -1, "Этаж -1", 0, 0, Array.Empty<long>(), "плита КР");
        TepModelSnapshot snapshot = SnapshotFactory.Create(undergroundPerimeter: measure);

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult perimeter = report.Find("perimeter-underground")!;
        await Assert.That(perimeter.Result.Status).IsEqualTo(TepResultStatus.NoData);
        await Assert.That(perimeter.Result.Note!).Contains("Плита КР");
    }

    [Test]
    public async Task Calculate_WithoutMeasureAndContour_ReturnsNoData()
    {
        TepReport report = new TepCalculator().Calculate(SnapshotFactory.Create(), new TepSettings());

        TepPositionResult perimeter = report.Find("perimeter-underground")!;
        await Assert.That(perimeter.Result.Status).IsEqualTo(TepResultStatus.NoData);
    }

    [Test]
    public async Task FilterByCorpus_KeepsUndergroundPerimeterMeasure()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            elements: new[] { SnapshotFactory.Element("Стены", -1, corpus: "Корпус 1") },
            undergroundPerimeter: Measure(40));

        TepModelSnapshot filtered = snapshot.FilterByCorpus("Корпус 1");

        await Assert.That(filtered.UndergroundPerimeter).IsNotNull();
        await Assert.That(filtered.UndergroundPerimeter!.PerimeterMeters).IsEqualTo(40d);
        await Assert.That(filtered.UndergroundPerimeter.FloorNumber).IsEqualTo(-1);
    }
}
