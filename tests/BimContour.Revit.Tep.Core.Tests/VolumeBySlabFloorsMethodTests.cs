using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Позиции 13/14 «Строительный объём НЧ/ПЧ»: значение — сумма объёмов этажей, где объём этажа =
///     площадь плиты перекрытия КР × высота этажа (расстояние до следующего уровня).
/// </summary>
public sealed class VolumeBySlabFloorsMethodTests
{
    private static TepFloorVolumeMeasure Volume(int floor, double area, double height, string? note = null) =>
        new(
            documentKey: "active",
            elementIds: new long[] { 200 + floor },
            floorNumber: floor,
            levelName: "Этаж " + floor.ToString(System.Globalization.CultureInfo.InvariantCulture),
            areaSquareMeters: area,
            heightMeters: height,
            volumeCubicMeters: area * height,
            createdElementIds: Array.Empty<long>(),
            source: "плита КР",
            note: note);

    [Test]
    public async Task Calculate_SumsFloorVolumesPerPart()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            slabVolumes: new[]
            {
                Volume(1, 100, 4),
                Volume(2, 90, 3),
                Volume(-1, 80, 5)
            });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult above = report.Find("volume-above-ground")!;
        TepPositionResult underground = report.Find("volume-underground")!;
        await Assert.That(above.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(above.Result.Value!.Value, 2)).IsEqualTo(670d);
        await Assert.That(above.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.VolumeAboveSlabFloors);
        await Assert.That(above.Result.DemonstrableFloors).IsEquivalentTo(new[] { 1, 2 });
        await Assert.That(underground.Result.Status).IsEqualTo(TepResultStatus.Calculated);
        await Assert.That(Math.Round(underground.Result.Value!.Value, 2)).IsEqualTo(400d);
        await Assert.That(underground.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.VolumeUndergroundSlabFloors);
    }

    [Test]
    public async Task Calculate_ApproximateFloor_Warns()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            slabVolumes: new[] { Volume(1, 100, 4, note: "плита из связи, контур в плане") });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult above = report.Find("volume-above-ground")!;
        await Assert.That(above.Result.Status).IsEqualTo(TepResultStatus.Warning);
        await Assert.That(Math.Round(above.Result.Value!.Value, 2)).IsEqualTo(400d);
        await Assert.That(above.Result.Note!).Contains("приблизительный");
    }

    [Test]
    public async Task Calculate_WithoutVolumes_ReturnsNoData()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create();

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult above = report.Find("volume-above-ground")!;
        TepPositionResult underground = report.Find("volume-underground")!;
        await Assert.That(above.Result.Status).IsEqualTo(TepResultStatus.NoData);
        await Assert.That(underground.Result.Status).IsEqualTo(TepResultStatus.NoData);
    }

    [Test]
    public async Task FilterByCorpus_KeepsVolumeMeasures()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            elements: new[] { SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1") },
            slabVolumes: new[] { Volume(1, 100, 4) });

        TepModelSnapshot filtered = snapshot.FilterByCorpus("Корпус 1");

        await Assert.That(filtered.SlabVolumes.Count).IsEqualTo(1);
        await Assert.That(filtered.SlabVolumes[0].VolumeCubicMeters).IsEqualTo(400d);
    }
}
