using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Позиция 6 «Периметры НЧ»: основной расчёт берёт измерение Revit-слоя по плите перекрытия
///     <b>над цоколем</b> (линия наружных несущих колонн), альтернативный метод — по плите 1-го этажа;
///     без измерения позиция возвращается к контурному расчёту ГНС со статусом «Предупреждение».
/// </summary>
public sealed class PlinthPerimeterMethodTests
{
    private const string Plinth = "perimeter-above-ground";

    private static TepPlinthPerimeterMeasure Measure(int floor, double perimeter) =>
        new(
            documentKey: "active",
            elementIds: new long[] { 100012 },
            floorNumber: floor,
            levelName: "Этаж " + floor,
            areaSquareMeters: 2407.5,
            perimeterMeters: perimeter,
            createdElementIds: new long[] { 1, 2, 3 },
            source: "плита КР",
            note: null,
            corpus: "Стилобат");

    [Test]
    public async Task Calculate_UsesFloorAbovePlinthMeasurement()
    {
        // Периметр НЧ — по плите над цоколем (2-й этаж): её контур повторяет линию наружных колонн,
        // поэтому 331,41 м плиты 1-го этажа (с вырезами под проезды) не берётся.
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            slabPerimeters: new[] { Measure(1, 331.41), Measure(2, 257.9) });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult perimeter = report.Find(Plinth)!;
        await Assert.That(Math.Round(perimeter.Result.Value!.Value, 2)).IsEqualTo(257.9d);
        await Assert.That(perimeter.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(perimeter.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.PlinthPerimeterSlabWall);
        await Assert.That(perimeter.Result.Trace.Sections.Count).IsGreaterThan(1);
        await Assert.That(perimeter.Result.DemonstrableFloors.Count).IsEqualTo(1);
        await Assert.That(perimeter.Result.DemonstrableFloors[0]).IsEqualTo(2);
    }

    [Test]
    public async Task Calculate_OwnSlabMethod_UsesPlinthSlabMeasurement()
    {
        // Альтернативный метод — прежний расчёт по внешнему контуру плиты 1-го этажа.
        var settings = new TepSettings();
        settings.SetSelectedMethod(Plinth, TepPositionCatalog.MethodIds.PlinthPerimeterOwnSlab);
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            slabPerimeters: new[] { Measure(1, 331.41), Measure(2, 257.9) });

        TepReport report = new TepCalculator().Calculate(snapshot, settings);

        TepPositionResult perimeter = report.Find(Plinth)!;
        await Assert.That(Math.Round(perimeter.Result.Value!.Value, 2)).IsEqualTo(331.41d);
        await Assert.That(perimeter.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.PlinthPerimeterOwnSlab);
        await Assert.That(perimeter.Result.DemonstrableFloors[0]).IsEqualTo(1);
    }

    [Test]
    public async Task Calculate_FloorAboveMissing_UsesPlinthSlabMeasurement()
    {
        // Плиты над цоколем нет (одноэтажное здание) — берётся плита самого цоколя.
        TepModelSnapshot snapshot = SnapshotFactory.Create(slabPerimeters: new[] { Measure(1, 331.41) });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult perimeter = report.Find(Plinth)!;
        await Assert.That(perimeter.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(perimeter.Result.Value!.Value, 2)).IsEqualTo(331.41d);
        await Assert.That(perimeter.Result.DemonstrableFloors[0]).IsEqualTo(1);
    }

    [Test]
    public async Task Calculate_WithoutMeasure_FallsBackToContourWithWarning()
    {
        TepModelSnapshot model = TepFloorGeometryTests.Model();

        TepReport report = new TepCalculator().Calculate(model, new TepSettings());

        TepPositionResult perimeter = report.Find(Plinth)!;
        await Assert.That(perimeter.Result.Status).IsEqualTo(TepResultStatus.Warning);
        await Assert.That(Math.Round(perimeter.Result.Value!.Value, 2)).IsEqualTo(40d);
        await Assert.That(perimeter.Result.Note!).Contains("Плита КР");
    }

    [Test]
    public async Task Calculate_WithMeasureWithoutValue_ReportsNoDataOfFallback()
    {
        // Нулевая длина (стену построить не удалось): основной расчёт не срабатывает, контур ГНС
        // в пустом снимке тоже не строится — позиция остаётся без данных с объяснением.
        TepModelSnapshot snapshot = SnapshotFactory.Create(slabPerimeters: new[] { Measure(2, 0) });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult perimeter = report.Find(Plinth)!;
        await Assert.That(perimeter.Result.Status).IsEqualTo(TepResultStatus.NoData);
        await Assert.That(perimeter.Result.Note!).Contains("Плита КР");
    }

    [Test]
    public async Task FilterByCorpus_KeepsPlinthPerimeterMeasure()
    {
        var measure = new TepPlinthPerimeterMeasure("active", new long[] { 1 }, 1, "Этаж 1", 100, 40, Array.Empty<long>(), "плита КР");
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            elements: new[] { SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1") },
            plinthPerimeter: measure);

        TepModelSnapshot filtered = snapshot.FilterByCorpus("Корпус 1");

        await Assert.That(filtered.PlinthPerimeter).IsNotNull();
        await Assert.That(filtered.PlinthPerimeter!.PerimeterMeters).IsEqualTo(40d);
    }
}
