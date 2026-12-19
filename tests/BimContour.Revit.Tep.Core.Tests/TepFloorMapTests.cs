using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Карта этажей: отметка следующего уровня, по которой считается высота этажа (позиция 12 —
///     произведение периметра плиты на высоту, позиция 13 — площадь плиты на высоту).
/// </summary>
public sealed class TepFloorMapTests
{
    private static TepLevelInfo Level(int? floorNumber, double elevation, string name) =>
        new("active", name, elevation, floorNumber);

    [Test]
    public async Task GetNextElevation_NextNumberedFloor_ReturnsItsElevation()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(levels: new[]
        {
            Level(1, 0, "01 Этаж_+0.000"),
            Level(2, 5.1, "02 Этаж_+5.100")
        });

        TepFloorMap map = TepFloorMap.Build(snapshot, new TepSettings());

        await Assert.That(map.GetNextElevation(1)).IsEqualTo(5.1d);
    }

    [Test]
    public async Task GetNextElevation_TopFloor_ReturnsRoofLevelAbove()
    {
        // Кровля не разбирается как номер этажа из имени, но она и есть следующий уровень Revit.
        TepModelSnapshot snapshot = SnapshotFactory.Create(levels: new[]
        {
            Level(22, 84.0, "22 Этаж_+84.000"),
            Level(23, 87.9, "23 Этаж_+87.900"),
            Level(null, 91.8, "Кровля_+91.800"),
            Level(null, 95.9, "Парапет_+95.900")
        });

        TepFloorMap map = TepFloorMap.Build(snapshot, new TepSettings());

        await Assert.That(map.GetNextElevation(23)).IsEqualTo(91.8d);
    }

    [Test]
    public async Task GetNextElevation_NoLevelAbove_ReturnsNull()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(levels: new[]
        {
            Level(1, 0, "01 Этаж_+0.000"),
            Level(2, 3.0, "02 Этаж_+3.000")
        });

        TepFloorMap map = TepFloorMap.Build(snapshot, new TepSettings());

        await Assert.That(map.GetNextElevation(2)).IsNull();
    }

    [Test]
    public async Task GetNextElevation_UndergroundMinusOne_ReturnsFirstFloor()
    {
        TepModelSnapshot snapshot = SnapshotFactory.Create(levels: new[]
        {
            Level(-1, -3.0, "Этаж_-1_-3.000"),
            Level(1, 0, "01 Этаж_+0.000")
        });

        TepFloorMap map = TepFloorMap.Build(snapshot, new TepSettings());

        await Assert.That(map.GetNextElevation(-1)).IsEqualTo(0d);
    }

    [Test]
    public async Task GetNextElevation_LevelOfAnotherDocument_IsNotUsed()
    {
        // Отметки уровней связи — в координатах связи: уровень «Кровля» из другого документа не должен
        // задавать высоту этажа активного документа.
        var levels = new[]
        {
            Level(1, 0, "01 Этаж_+0.000"),
            new TepLevelInfo("link", "Кровля_+3.000", 3.0, null)
        };
        TepModelSnapshot snapshot = SnapshotFactory.Create(levels: levels);

        TepFloorMap map = TepFloorMap.Build(snapshot, new TepSettings());

        await Assert.That(map.GetNextElevation(1)).IsNull();
    }
}
