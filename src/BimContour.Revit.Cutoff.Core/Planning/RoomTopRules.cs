using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BimContour.Revit.Cutoff.Core.Planning;

/// <summary>
///     Чистые правила выбора верхней отметки помещения по отметкам низа перекрытий над его
///     сэмплами. Логика перенесена из алгоритма-источника (прежней редакции,
///     <c>RoomHeightToSlab.Analyze</c>) без зависимостей от Revit API, чтобы её можно было
///     проверить юнит-тестами.
/// </summary>
public static class RoomTopRules
{
    /// <summary>
    ///     Шаг группировки отметок для правила преобладающего перекрытия этажа, мм.
    /// </summary>
    public const double GroupingStepMm = 10;

    /// <summary>
    ///     Сколько помещений этажа должны дать одинаковую верхнюю отметку, чтобы она считалась
    ///     преобладающей (лестницы и сквозные проёмы тянутся к плоскости этажа).
    /// </summary>
    public const int PrevailingMinimumRooms = 3;

    /// <summary>
    ///     Выбирает отметку верха помещения по отметкам низа перекрытия, найденным над сэмплами.
    ///     Если разброс попаданий больше допуска, помещение останавливается на самом низком
    ///     перекрытии (объём не должен проходить сквозь плиту), иначе берётся среднее.
    /// </summary>
    /// <param name="undersideValues">Отметки низа перекрытия над сэмплами помещения (в футах проекта).</param>
    /// <param name="tolerance">Допуск, в тех же единицах, что и отметки.</param>
    /// <returns>Отметка верха; <see langword="null" />, если попаданий нет.</returns>
    public static double? ChooseTargetTop(IReadOnlyList<double> undersideValues, double tolerance)
    {
        if (undersideValues is null || undersideValues.Count == 0) return null;

        var min = undersideValues.Min();
        var max = undersideValues.Max();
        return max - min > tolerance ? min : undersideValues.Average();
    }

    /// <summary>
    ///     Группирует верхние отметки помещений этажа по шагу <paramref name="groupingStepMm" /> и
    ///     возвращает преобладающую отметку, если её набралось не меньше
    ///     <see cref="PrevailingMinimumRooms" /> помещений. Такая отметка заменяет выбросы вверх,
    ///     из-за которых лестничные клетки тянулись бы до кровли и пересекались с чужими объёмами.
    /// </summary>
    /// <param name="targetTops">Верхние отметки помещений одного этажа (футы проекта).</param>
    /// <param name="groupingStepMm">Шаг группировки, мм.</param>
    /// <returns>Преобладающая отметка или <see langword="null" />, если её нет.</returns>
    public static double? PrevailingTop(IReadOnlyList<double> targetTops, double groupingStepMm = GroupingStepMm)
    {
        if (targetTops is null || targetTops.Count == 0) return null;

        var prevailing = targetTops
            .GroupBy(value => Math.Round(value * 304.8 / groupingStepMm) * groupingStepMm)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key)
            .First();

        return prevailing.Count() >= PrevailingMinimumRooms ? prevailing.Average() : null;
    }

    /// <summary>
    ///     Параметр, по которому отметку относят к полосе группировки (10 мм в миллиметрах, как в
    ///     исходном алгоритме).
    /// </summary>
    public static double GroupMillimetres(double valueFeet, double groupingStepMm = GroupingStepMm)
        => Math.Round(valueFeet * 304.8 / groupingStepMm) * groupingStepMm;

    /// <summary>
    ///     Подбирает верхний уровень помещения: первый уровень с отметкой не ниже целевой (с
    ///     допуском), а если цель выше всех уровней — ближайший по модулю разницы. Возвращает
    ///     индекс в <paramref name="levelElevations" /> или -1, если уровней нет.
    /// </summary>
    /// <param name="levelElevations">Отметки уровней документа (футы), порядок не важен.</param>
    /// <param name="constraintTarget">Целевая отметка верха в системе параметров помещения (футы).</param>
    /// <param name="tolerance">Допуск сравнения отметок (футы).</param>
    public static int ChooseUpperLevelIndex(
        IReadOnlyList<double> levelElevations,
        double constraintTarget,
        double tolerance)
    {
        if (levelElevations is null || levelElevations.Count == 0) return -1;

        var above = -1;
        for (var index = 0; index < levelElevations.Count; index++)
        {
            var elevation = levelElevations[index];
            if (elevation < constraintTarget - tolerance) continue;
            if (above < 0 || elevation < levelElevations[above]) above = index;
        }

        if (above >= 0) return above;

        var closest = 0;
        for (var index = 1; index < levelElevations.Count; index++)
        {
            if (Math.Abs(levelElevations[index] - constraintTarget)
                < Math.Abs(levelElevations[closest] - constraintTarget))
            {
                closest = index;
            }
        }

        return closest;
    }

    /// <summary>
    ///     Помещение уже стоит правильно: отметка верха совпадает с целью в пределах допуска и
    ///     верхний уровень — именно подобранный (при другом уровне смещение компенсирует отметку,
    ///     но запись всё равно нужна).
    /// </summary>
    public static bool IsAlreadyCorrect(
        double currentTop,
        double targetTop,
        double tolerance,
        long currentUpperLevelId,
        long targetUpperLevelId)
        => Math.Abs(currentTop - targetTop) <= tolerance && currentUpperLevelId == targetUpperLevelId;

    /// <summary>
    ///     Выброс вверх: верх помещения выше преобладающей отметки этажа больше допуска. Правило
    ///     преобладающей отметки опускает только такие помещения (вверх не поднимает).
    /// </summary>
    public static bool ShouldAdjustUpward(double targetTop, double prevailingTop, double tolerance)
        => targetTop > prevailingTop + tolerance;

    /// <summary>
    ///     Диагностическая строка распределения отметок низа перекрытия над сэмплами помещения:
    ///     группировка по корзине <see cref="GroupingStepMm" />, сортировка по количеству,
    ///     формат «&lt;средняя отметка&gt;mm:&lt;количество&gt;».
    /// </summary>
    /// <param name="undersideValues">Отметки низа перекрытия (футы проекта).</param>
    public static string BuildHitGroups(IReadOnlyList<double> undersideValues)
    {
        if (undersideValues is null || undersideValues.Count == 0) return string.Empty;

        return string.Join(", ", undersideValues
            .GroupBy(value => GroupMillimetres(value))
            .OrderByDescending(group => group.Count())
            .Select(group => Math.Round(group.Average(value => value) * 304.8, 1)
                .ToString("0.#", CultureInfo.CurrentCulture) + "mm:" + group.Count()));
    }
}
