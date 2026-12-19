using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Высота этажа (позиции 24–27): формула «низ плиты КР вышележащего этажа − верх плиты этого
///     этажа − 0,150 м», а на самом нижнем подземном этаже плитой основания служит фундаментная плита.
/// </summary>
public sealed class TepFloorHeightsTests
{
    private static TepElementRecord Slab(
        long elementId,
        int floor,
        string levelName,
        string typeCode,
        double minZ,
        double maxZ,
        double area) =>
        new(
            "active",
            elementId,
            "Перекрытия",
            TepElementKind.Floor,
            "КР_Перекрытие",
            "КР",
            typeCode,
            floor,
            floor < 0,
            levelName,
            minZ,
            maxZ,
            area,
            null,
            null,
            null);

    [Test]
    public async Task Resolve_Minus2_UsesFoundationPlateInsteadOfMisplacedFloorSlab()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: new[]
            {
                SnapshotFactory.Level(-2, -4.95, "-02 Этаж_-4.950"),
                SnapshotFactory.Level(-1, -1.35, "-01 Этаж_-1.350"),
                SnapshotFactory.Level(1, 0, "01 Этаж_+0.000")
            },
            elements: new[]
            {
                Slab(890939, -1, "-01 Этаж_-1.350", "08.01.07", -1.80, -1.50, 4927.56),
                Slab(891863, -2, "-02 Этаж_-5.400", "08.01.01", -6.55, -5.55, 5646.07),
                Slab(100016, -2, "-02 Этаж_-5.400", "08.01.07", -2.20, -1.50, 15.27)
            });
        var context = new TepCalculationContext(snapshot, new TepSettings(), Array.Empty<string>());

        TepFloorHeight height = TepFloorHeights.Resolve(context, -2);

        await Assert.That(height.HeightMeters).IsNotNull();
        await Assert.That(Math.Round(height.HeightMeters!.Value, 2)).IsEqualTo(3.60d);
    }

    [Test]
    public async Task Resolve_Minus1_KeepsSlabPairFormula()
    {
        // Регрессия прежнего поведения: высота −1 = низ плиты 1-го этажа − верх плиты −1 − 0,150.
        TepModelSnapshot snapshot = SnapshotFactory.Create(
            levels: new[]
            {
                SnapshotFactory.Level(-1, -1.35, "-01 Этаж_-1.350"),
                SnapshotFactory.Level(1, 0, "01 Этаж_+0.000")
            },
            elements: new[]
            {
                Slab(890939, -1, "-01 Этаж_-1.350", "08.01.07", -1.80, -1.50, 4927.56),
                Slab(1171030, 1, "01 Этаж_+3.900", "08.01.07", 3.65, 3.95, 490.60)
            });
        var context = new TepCalculationContext(snapshot, new TepSettings(), Array.Empty<string>());

        TepFloorHeight height = TepFloorHeights.Resolve(context, -1);

        await Assert.That(height.HeightMeters).IsNotNull();
        await Assert.That(Math.Round(height.HeightMeters!.Value, 2)).IsEqualTo(5.00d);
    }
}
