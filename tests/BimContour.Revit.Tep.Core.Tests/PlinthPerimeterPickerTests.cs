using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Выбор плиты для периметра НЧ (позиция 6): по умолчанию — плита перекрытия над цоколем
///     (2-й этаж, линия наружных несущих колонн), без неё — плита самого цоколя (1-й этаж).
/// </summary>
public sealed class PlinthPerimeterPickerTests
{
    private static TepPlinthPerimeterMeasure Measure(int floor, double perimeter) =>
        new("active", new long[] { floor }, floor, "Этаж " + floor, 100, perimeter, Array.Empty<long>(), "плита КР");

    [Test]
    public async Task SelectFloorAbovePlinth_PrefersFloorAbove()
    {
        TepPlinthPerimeterMeasure? measure = TepPlinthPerimeterPicker.SelectFloorAbovePlinth(
            new[] { Measure(1, 331.41), Measure(2, 257.9) });

        await Assert.That(measure).IsNotNull();
        await Assert.That(measure!.FloorNumber).IsEqualTo(2);
        await Assert.That(measure.PerimeterMeters).IsEqualTo(257.9d);
    }

    [Test]
    public async Task SelectFloorAbovePlinth_FallsBackToPlinthSlab()
    {
        TepPlinthPerimeterMeasure? measure = TepPlinthPerimeterPicker.SelectFloorAbovePlinth(new[] { Measure(1, 331.41) });

        await Assert.That(measure).IsNotNull();
        await Assert.That(measure!.FloorNumber).IsEqualTo(1);
    }

    [Test]
    public async Task SelectFloorAbovePlinth_ReturnsNullWithoutMeasures()
    {
        await Assert.That(TepPlinthPerimeterPicker.SelectFloorAbovePlinth(null)).IsNull();
        await Assert.That(TepPlinthPerimeterPicker.SelectFloorAbovePlinth(Array.Empty<TepPlinthPerimeterMeasure>())).IsNull();
    }

    [Test]
    public async Task SelectPlinthSlab_TakesOnlyPlinthFloor()
    {
        TepPlinthPerimeterMeasure? measure = TepPlinthPerimeterPicker.SelectPlinthSlab(
            new[] { Measure(2, 257.9), Measure(1, 331.41) });

        await Assert.That(measure).IsNotNull();
        await Assert.That(measure!.FloorNumber).IsEqualTo(1);
        await Assert.That(TepPlinthPerimeterPicker.SelectPlinthSlab(new[] { Measure(2, 257.9) })).IsNull();
    }
}
