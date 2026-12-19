using BimContour.Revit.Tep.Core.Floors;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Выбор уровня активного документа для проверочной геометрии: точное совпадение номера/имени уровня
///     и фолбэк по ближайшей отметке со смещением проверочного элемента.
/// </summary>
public sealed class TepActiveLevelSelectorTests
{
    private static TepActiveLevel Level(int? floorNumber, string name, double elevationMeters) =>
        new(floorNumber, name, elevationMeters);

    [Test]
    public async Task Select_ExactFloorNumber_ReturnsLevelWithoutOffset()
    {
        var levels = new List<TepActiveLevel>
        {
            Level(1, "Этаж 1", 0),
            Level(-1, "Этаж -1", -5.55)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(levels, -1, levelName: null, targetElevationMeters: null);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("Этаж -1");
        await Assert.That(choice.OffsetMeters).IsEqualTo(0d);
        await Assert.That(choice.IsApproximate).IsFalse();
    }

    [Test]
    public async Task Select_ExactFloorNumberWithinTolerance_ReturnsLevelWithoutOffset()
    {
        // Отметка элемента совпадает с уровнем в пределах допуска (верх плиты = отметка уровня +
        // толщина/подготовка): номеру этажа верим, смещения нет.
        var levels = new List<TepActiveLevel>
        {
            Level(1, "Этаж 1", 0),
            Level(2, "Этаж 2", 5.1)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(levels, 2, levelName: null, targetElevationMeters: 5.35);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("Этаж 2");
        await Assert.That(choice.OffsetMeters).IsEqualTo(0d);
        await Assert.That(choice.IsApproximate).IsFalse();
    }

    [Test]
    public async Task Select_ExactFloorNumberFarElevation_FallsBackToNearestByGeometry()
    {
        // Номер этажа совпал, но элемент стоит на 44,75 м выше уровня: это чужой уровень (например,
        // номер в имени уровня оказался отметкой) — проверочная геометрия ставится по отметке элемента.
        var levels = new List<TepActiveLevel>
        {
            Level(1, "Этаж 1", 0),
            Level(2, "Этаж 2", 5.25)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(levels, 1, levelName: null, targetElevationMeters: 50);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("Этаж 2");
        await Assert.That(Math.Round(choice.OffsetMeters, 6)).IsEqualTo(Math.Round(44.75, 6));
        await Assert.That(choice.IsApproximate).IsTrue();
    }

    [Test]
    public async Task Select_ExactNameFarElevation_FallsBackToNearestByGeometry()
    {
        // Одноимённый уровень сдвинут относительно геометрии на 5,4 м: плита на уровне 13 стоит на
        // +54,30 м, поэтому проверочная площадь ставится на ближайший уровень 14 со смещением 1,50 м.
        var levels = new List<TepActiveLevel>
        {
            Level(13, "13 Этаж_+48.900", 48.9),
            Level(14, "14 Этаж_+52.800", 52.8)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(
            levels, 13, "13 Этаж_+48.900", targetElevationMeters: 54.3);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("14 Этаж_+52.800");
        await Assert.That(Math.Round(choice.OffsetMeters, 6)).IsEqualTo(Math.Round(1.5, 6));
        await Assert.That(choice.IsApproximate).IsTrue();
    }

    [Test]
    public async Task Select_ExactLevelName_WhenFloorNumberNotFilled()
    {
        // У уровней активного документа не заполнен параметр этажа — совпадение по имени уровня
        // (с пробелами по краям) считается точным: элемент стоит на своём уровне.
        var levels = new List<TepActiveLevel>
        {
            Level(null, "Этаж -1", -5.55),
            Level(null, "Этаж 1", 0)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(levels, -1, " Этаж -1 ", -5.55);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("Этаж -1");
        await Assert.That(choice.OffsetMeters).IsEqualTo(0d);
        await Assert.That(choice.IsApproximate).IsFalse();
    }

    [Test]
    public async Task Select_ExactNameWithoutElevationAgreement_ReturnsLevelForWalls()
    {
        // Проверочные стены ставятся на сам уровень, даже если он сдвинут относительно плиты:
        // высота стены считается по уровням, и смещение на верх плиты перекрывало бы соседние стены
        // (Revit откатывал транзакцию построения).
        var levels = new List<TepActiveLevel>
        {
            Level(13, "13 Этаж_+48.900", 48.9),
            Level(14, "14 Этаж_+52.800", 52.8)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(
            levels, 13, "13 Этаж_+48.900", targetElevationMeters: 54.3, requireElevationAgreement: false);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("13 Этаж_+48.900");
        await Assert.That(choice.OffsetMeters).IsEqualTo(0d);
        await Assert.That(choice.IsApproximate).IsFalse();
    }

    [Test]
    public async Task Select_NoExactLevel_FallsBackToNearestDownForUndergroundPlate()
    {
        // Плита ПЧ из связи (верх −5,55 м), а в активной модели только надземные уровни 0 и 5,25 м:
        // проверочная стена ставится на уровень 0 со смещением вниз на 5,55 м.
        var levels = new List<TepActiveLevel>
        {
            Level(1, "Этаж 1", 0),
            Level(2, "Этаж 2", 5.25)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(levels, -1, levelName: null, targetElevationMeters: -5.55);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("Этаж 1");
        await Assert.That(Math.Round(choice.OffsetMeters, 6)).IsEqualTo(Math.Round(-5.55, 6));
        await Assert.That(choice.IsApproximate).IsTrue();
    }

    [Test]
    public async Task Select_NoExactLevel_FallsBackToNearestUp()
    {
        // Отметка выше верхнего уровня активной модели: ближайший — верхний, смещение вверх.
        var levels = new List<TepActiveLevel>
        {
            Level(1, "Этаж 1", 0),
            Level(10, "Этаж 10", 39.44)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(levels, 11, levelName: null, targetElevationMeters: 50);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("Этаж 10");
        await Assert.That(Math.Round(choice.OffsetMeters, 6)).IsEqualTo(Math.Round(10.56, 6));
        await Assert.That(choice.IsApproximate).IsTrue();
    }

    [Test]
    public async Task Select_NoMatchAndNoElevation_ReturnsNull()
    {
        var levels = new List<TepActiveLevel> { Level(1, "Этаж 1", 0) };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(levels, -1, "Этаж -1", targetElevationMeters: null);

        await Assert.That(choice).IsNull();
    }

    [Test]
    public async Task Select_EmptyLevels_ReturnsNull()
    {
        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(
            Array.Empty<TepActiveLevel>(), 1, "Этаж 1", targetElevationMeters: 0);

        await Assert.That(choice).IsNull();
    }

    [Test]
    public async Task Select_EquidistantLevels_PrefersLowerElevation()
    {
        // Расстояние до обоих уровней одинаково — выбор не должен зависеть от порядка в списке:
        // берётся уровень ниже по отметке.
        var levels = new List<TepActiveLevel>
        {
            Level(null, "Верхний", 15),
            Level(null, "Нижний", 5)
        };
        var reversed = new List<TepActiveLevel>
        {
            Level(null, "Нижний", 5),
            Level(null, "Верхний", 15)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(levels, 3, levelName: null, targetElevationMeters: 10);
        TepActiveLevelChoice? choiceReversed = TepActiveLevelSelector.Select(reversed, 3, levelName: null, targetElevationMeters: 10);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("Нижний");
        await Assert.That(choice.IsApproximate).IsTrue();
        await Assert.That(choiceReversed!.Level.Name).IsEqualTo("Нижний");
    }

    [Test]
    public async Task Select_EquidistantLevelsAtSameElevation_PrefersOrdinalName()
    {
        var levels = new List<TepActiveLevel>
        {
            Level(null, "Уровень Б", 5),
            Level(null, "Уровень А", 5)
        };

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(levels, 3, levelName: null, targetElevationMeters: 10);

        await Assert.That(choice).IsNotNull();
        await Assert.That(choice!.Level.Name).IsEqualTo("Уровень А");
        await Assert.That(choice.IsApproximate).IsTrue();
    }
}
