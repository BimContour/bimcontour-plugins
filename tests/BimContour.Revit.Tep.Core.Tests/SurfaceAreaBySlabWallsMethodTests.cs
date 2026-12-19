using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Позиция 12 «Площади поверхности зданий (выше 0)»: по каждому надземному этажу периметр стены,
///     построенной по плите КР, умножается на расстояние между уровнем этажа и следующим уровнем.
/// </summary>
public sealed class SurfaceAreaBySlabWallsMethodTests
{
    private static TepPlinthPerimeterMeasure Ring(int floor, double perimeter) =>
        new(
            documentKey: "active",
            elementIds: new long[] { 100 + floor },
            floorNumber: floor,
            levelName: "Этаж " + floor.ToString(System.Globalization.CultureInfo.InvariantCulture),
            areaSquareMeters: 1000,
            perimeterMeters: perimeter,
            createdElementIds: Array.Empty<long>(),
            source: "плита КР");

    [Test]
    public async Task Calculate_SummsPerimeterTimesLevelDistance()
    {
        var levels = new[]
        {
            SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 4), SnapshotFactory.Level(3, 8)
        };
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: levels,
            slabPerimeters: new[] { Ring(1, 10), Ring(2, 20) });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult surface = report.Find("surface-area-above")!;
        // (10 × (4 − 0)) + (20 × (8 − 4)) = 120.
        await Assert.That(Math.Round(surface.Result.Value!.Value, 2)).IsEqualTo(120d);
        await Assert.That(surface.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(surface.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.SurfaceAreaSlabWalls);
        await Assert.That(surface.Result.Trace.Sections.Count).IsEqualTo(2);
        await Assert.That(surface.Result.DemonstrableFloors.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Calculate_MissingNextLevel_WarnsAndSkipsFloor()
    {
        var levels = new[] { SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 3) };
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: levels,
            slabPerimeters: new[] { Ring(1, 10), Ring(2, 20) });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult surface = report.Find("surface-area-above")!;
        // У этажа 2 нет следующего уровня — в сумму вошёл только этаж 1: 10 × 3 = 30.
        await Assert.That(Math.Round(surface.Result.Value!.Value, 2)).IsEqualTo(30d);
        await Assert.That(surface.Result.Status).IsEqualTo(TepResultStatus.Warning);
        await Assert.That(surface.Result.Note!).Contains("этажей: 2");
    }

    [Test]
    public async Task Calculate_TopFloorMeasuredToRoofLevel()
    {
        // Верхний этаж: следующего по номеру уровня нет, но выше лежит кровля — по методике высота
        // этажа — расстояние до следующего уровня Revit, поэтому верхний этаж входит в поверхность.
        var levels = new[]
        {
            SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 3.9),
            new TepLevelInfo("active", "Кровля_+7.800", 7.8, null)
        };
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: levels,
            slabPerimeters: new[] { Ring(1, 10), Ring(2, 20) });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult surface = report.Find("surface-area-above")!;
        // (10 × 3,9) + (20 × 3,9) = 117.
        await Assert.That(Math.Round(surface.Result.Value!.Value, 2)).IsEqualTo(117d);
        await Assert.That(surface.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(surface.Result.DemonstrableFloors.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Calculate_WithoutMeasures_ReturnsNoData()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create();

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult surface = report.Find("surface-area-above")!;
        await Assert.That(surface.Result.Status).IsEqualTo(TepResultStatus.NoData);
        await Assert.That(surface.Result.Note!).Contains("плит КР");
    }

    [Test]
    public async Task FilterByCorpus_KeepsSlabPerimeters()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            elements: new[] { SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1") },
            slabPerimeters: new[] { Ring(1, 10), Ring(2, 20) });

        TepModelSnapshot filtered = snapshot.FilterByCorpus("Корпус 1");

        await Assert.That(filtered.SlabPerimeters.Count).IsEqualTo(2);
        await Assert.That(filtered.SlabPerimeters[0].PerimeterMeters).IsEqualTo(10d);
    }
}
