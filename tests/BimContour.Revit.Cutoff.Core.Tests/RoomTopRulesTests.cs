using BimContour.Revit.Cutoff.Core.Planning;

namespace BimContour.Revit.Cutoff.Core.Tests;

/// <summary>
///     Проверки выбора верхней отметки помещения: разброс низа перекрытия больше допуска — берётся
///     самое низкое перекрытие, иначе среднее; преобладающая отметка этажа набирается тремя
///     помещениями.
/// </summary>
public sealed class RoomTopRulesTests
{
    private const double Tolerance = 10.0 / 304.8;

    [Test]
    public async Task ChooseTargetTop_NoHits_ReturnsNull()
    {
        await Assert.That(RoomTopRules.ChooseTargetTop(Array.Empty<double>(), Tolerance)).IsNull();
    }

    [Test]
    public async Task ChooseTargetTop_SmallSpread_ReturnsAverage()
    {
        // 3.0 and 3.01 ft differ by ~3 mm — within tolerance, so the average is used.
        var target = RoomTopRules.ChooseTargetTop(new[] { 3.0, 3.01 }, Tolerance);

        await Assert.That(target).IsNotNull();
        await Assert.That(Math.Abs(target!.Value - 3.005) < 1e-9).IsTrue();
    }

    [Test]
    public async Task ChooseTargetTop_WideSpread_ReturnsLowestSlab()
    {
        var target = RoomTopRules.ChooseTargetTop(new[] { 3.0, 3.5 }, Tolerance);

        await Assert.That(target).IsNotNull();
        await Assert.That(target!.Value).IsEqualTo(3.0);
    }

    [Test]
    public async Task PrevailingTop_ThreeMatchingRooms_ReturnsTheirAverage()
    {
        // 3.0 / 3.0005 / 3.001 ft all fall into the same 10 mm bin (914.4–914.7 mm); 12 ft is an outlier.
        var tops = new[] { 3.000, 3.0005, 3.001, 12.0 };
        var prevailing = RoomTopRules.PrevailingTop(tops, 10);

        await Assert.That(prevailing).IsNotNull();
        await Assert.That(Math.Abs(prevailing!.Value - (3.000 + 3.0005 + 3.001) / 3.0) < 1e-9).IsTrue();
    }

    [Test]
    public async Task PrevailingTop_TwoMatchingRooms_ReturnsNull()
    {
        var tops = new[] { 3.0, 3.005, 12.0, 12.5 };

        await Assert.That(RoomTopRules.PrevailingTop(tops, 10)).IsNull();
    }
}
