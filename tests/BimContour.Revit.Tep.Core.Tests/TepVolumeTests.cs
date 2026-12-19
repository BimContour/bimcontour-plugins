using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Строительные объёмы (позиции 13/14): объём считается по внешнему контуру плиты (отверстия и
///     внутренние вырезы не вычитаются), а объём ПЧ — площадь фундаментного перекрытия × Σ высот
///     подземных этажей.
/// </summary>
public sealed class TepVolumeTests
{
    private static TepFloorVolumeMeasure Measure(
        int floorNumber,
        double areaSquareMeters,
        double outerContourAreaSquareMeters,
        double heightMeters) =>
        new(
            "active",
            new long[] { 1_000 + floorNumber },
            floorNumber,
            "Этаж_" + floorNumber,
            areaSquareMeters,
            heightMeters,
            outerContourAreaSquareMeters * heightMeters,
            Array.Empty<long>(),
            "плита КР",
            corpus: null,
            outerContourAreaSquareMeters: outerContourAreaSquareMeters);

    [Test]
    public async Task Calculate_AboveGroundVolume_UsesOuterContourWithoutHoles()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: new[] { new TepLevelInfo("active", "Этаж_01", 0, 1), new TepLevelInfo("active", "Этаж_02", 4, 2) },
            elements: new[]
            {
                SnapshotFactory.Element("Перекрытия", 1, TepElementKind.Floor,
                    footprint: PolygonFactory.Rect(0, 0, 10, 10), elementId: 1, typeCode: "08.01.07", area: 100)
            },
            slabVolumes: new[]
            {
                // Площадь плиты по Revit 100 м², по внешнему контуру (без отверстий) — 110 м².
                Measure(1, areaSquareMeters: 100, outerContourAreaSquareMeters: 110, heightMeters: 4)
            });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult result = report.Find("volume-above-ground")!;
        await Assert.That(Math.Round(result.Result.Value!.Value, 2)).IsEqualTo(440d);
    }

    [Test]
    public async Task Calculate_UndergroundVolume_IsFoundationPlateAreaTimesSumOfHeights()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: new[]
            {
                new TepLevelInfo("active", "Этаж_-02", -9.75, -2),
                new TepLevelInfo("active", "Этаж_-01", -5.4, -1),
                new TepLevelInfo("active", "Этаж_01", 0, 1)
            },
            elements: new[]
            {
                SnapshotFactory.Element("Перекрытия", -1, TepElementKind.Floor,
                    footprint: PolygonFactory.Rect(0, 0, 10, 10), elementId: 2, typeCode: "08.01.07", area: 100)
            },
            slabVolumes: new[]
            {
                // −2: фундаментное перекрытие (площадь по внешнему контуру 4231,41 м²).
                Measure(-2, areaSquareMeters: 4166.03, outerContourAreaSquareMeters: 4231.41, heightMeters: 4.35),
                // −1: перекрытие КР (в объём ПЧ входит только своей высотой).
                Measure(-1, areaSquareMeters: 4143.63, outerContourAreaSquareMeters: 4143.63, heightMeters: 5.40)
            });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        TepPositionResult result = report.Find("volume-underground")!;
        // 4231,41 × (4,35 + 5,40) = 41 256,25 м³.
        await Assert.That(Math.Round(result.Result.Value!.Value, 2)).IsEqualTo(41256.25d);
    }

    [Test]
    public async Task Calculate_UndergroundVolume_FromSlabVolumes()
    {
        // Проверка выбора плиты этажа и расчёта объёма подземной части по измерениям.
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: new[]
            {
                SnapshotFactory.Level(-2, -5.4, "-02 Этаж_-5.400"),
                SnapshotFactory.Level(-1, -1.35, "-01 Этаж_-1.350"),
                SnapshotFactory.Level(1, 0, "01 Этаж_+0.000")
            },
            slabVolumes: new[]
            {
                Measure(-2, areaSquareMeters: 9927.65, outerContourAreaSquareMeters: 9927.65, heightMeters: 4.05),
                Measure(-1, areaSquareMeters: 4932.06, outerContourAreaSquareMeters: 4932.06, heightMeters: 5.45)
            });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        double volume = report.Find("volume-underground")!.Result.Value!.Value;
        // 9 927,65 × (4,05 + 5,45 = 9,50) = 94 312,675 м³ (было 83,25 м³).
        await Assert.That(Math.Abs(volume - 94312.675d) < 0.01d).IsTrue();
        double area = report.Find("area-underground")!.Result.Value!.Value;
        // Σ площадей плит подземных этажей: 9 927,65 (ФП нижнего) + 4 932,06 (−1) = 14 859,71 м².
        await Assert.That(Math.Abs(area - 14859.71d) < 0.01d).IsTrue();
    }

    [Test]
    public async Task Measure_WithoutOuterArea_FallsBackToPlateArea()
    {
        var measure = new TepFloorVolumeMeasure(
            "active", new long[] { 1 }, 2, "Этаж_02", 100, 3, 300, Array.Empty<long>(), "плита КР");

        await Assert.That(measure.OuterContourAreaSquareMeters).IsEqualTo(100d);
        await Assert.That(measure.VolumeCubicMeters).IsEqualTo(300d);
    }
}
