using System;
using System.Collections.Generic;

namespace BimContour.Revit.Tep.Core.Floors;

/// <summary>
///     Уровень активного документа, участвующий в выборе уровня для проверочного элемента:
///     номер этажа из параметра уровня, имя уровня и отметка уровня.
/// </summary>
public sealed class TepActiveLevel
{
    /// <summary>Создаёт описание уровня активного документа.</summary>
    /// <param name="floorNumber">Номер этажа из параметра уровня; <see langword="null" /> — параметр не заполнен.</param>
    /// <param name="name">Имя уровня Revit.</param>
    /// <param name="elevationMeters">Отметка уровня, м.</param>
    public TepActiveLevel(int? floorNumber, string name, double elevationMeters)
    {
        FloorNumber = floorNumber;
        Name = name;
        ElevationMeters = elevationMeters;
    }

    /// <summary>Номер этажа из параметра уровня; <see langword="null" /> — параметр не заполнен.</summary>
    public int? FloorNumber { get; }

    /// <summary>Имя уровня Revit.</summary>
    public string Name { get; }

    /// <summary>Отметка уровня, м.</summary>
    public double ElevationMeters { get; }
}

/// <summary>
///     Выбранный уровень активного документа и смещение проверочного элемента от его отметки.
/// </summary>
public sealed class TepActiveLevelChoice
{
    /// <summary>Создаёт выбор уровня.</summary>
    /// <param name="level">Уровень активного документа.</param>
    /// <param name="offsetMeters">
    ///     Смещение проверочного элемента от отметки уровня, м: отметка проверяемого элемента минус
    ///     <see cref="TepActiveLevel.ElevationMeters" />; положительное — элемент выше уровня.
    /// </param>
    /// <param name="isApproximate">Уровень выбран по ближайшей отметке, а не по точному совпадению номера/имени.</param>
    public TepActiveLevelChoice(TepActiveLevel level, double offsetMeters, bool isApproximate)
    {
        Level = level;
        OffsetMeters = offsetMeters;
        IsApproximate = isApproximate;
    }

    /// <summary>Уровень активного документа.</summary>
    public TepActiveLevel Level { get; }

    /// <summary>
    ///     Смещение проверочного элемента от отметки уровня, м: отметка проверяемого элемента минус
    ///     отметка уровня. Положительное — элемент выше уровня, отрицательное — ниже.
    /// </summary>
    public double OffsetMeters { get; }

    /// <summary>
    ///     Уровень выбран приблизительно — по ближайшей отметке: уровня с номером или именем проверяемого
    ///     этажа в активном документе нет, поэтому проверочный элемент смещается на <see cref="OffsetMeters" />.
    /// </summary>
    public bool IsApproximate { get; }
}

/// <summary>
///     Выбор уровня активного документа для проверочного элемента (проверочной стены по периметру
///     плиты, проверочного объёма этажа, проверочной площади по контуру).
/// </summary>
/// <remarks>
///     <para>
///         Правило размещения проверочной геометрии. Активный документ может не содержать уровня
///         проверяемого этажа: плиты КР берутся из связанной модели, где есть подземные уровни, а в
///         активной модели их может не быть. Поэтому уровень выбирается в таком порядке:
///     </para>
///     <list type="number">
///         <item>
///             точное совпадение номера этажа (<see cref="TepActiveLevel.FloorNumber" /> равен искомому)
///             и отметка элемента не расходится с отметкой уровня больше чем на
///             <see cref="ExactMatchElevationToleranceMeters" /> — уровень берётся как есть, смещение 0.
///             Если уровней с таким номером несколько, берётся первый подходящий в переданном списке;
///         </item>
///         <item>
///             точное совпадение имени уровня (после <see cref="string.Trim()" />, сравнение
///             <see cref="StringComparison.Ordinal" />) и та же проверка отметки — уровень берётся как
///             есть, смещение 0. Это запасной путь для документов, где параметр номера этажа у уровня
///             не заполнен;
///         </item>
///         <item>
///             если известна отметка проверяемого элемента — ближайший по модулю разницы отметок уровень:
///             проверочный элемент смещается на разницу отметок и помечается приблизительным
///             (<see cref="TepActiveLevelChoice.IsApproximate" />). При равном расстоянии выбирается
///             уровень ниже по отметке, затем — с меньшим именем (Ordinal), чтобы результат не зависел
///             от порядка уровней в списке;
///         </item>
///         <item>
///             иначе — <see langword="null" />: проверочную геометрию поставить не на что.
///         </item>
///     </list>
///     <para>
///         Смещение возвращается в метрах, как и отметки: Revit-слой пересчитывает его в футы при
///         создании проверочного элемента. Смещение положительное, если проверяемый элемент выше
///         выбранного уровня (например, плита надземного этажа при отсутствии нужного уровня).
///     </para>
/// </remarks>
public static class TepActiveLevelSelector
{
    /// <summary>
    ///     Допуск, м: отметка уровня и отметка элемента считаются одним и тем же местом. Точное
    ///     совпадение номера или имени уровня принимается, только если отметка элемента не расходится
    ///     с уровнем больше этого допуска; иначе проверочная геометрия ставится на ближайший уровень
    ///     со смещением по фактической отметке элемента.
    /// </summary>
    /// <remarks>
    ///     Уровни в моделях бывают сдвинуты относительно геометрии, а номер этажа в имени уровня
    ///     может оказаться отметкой. Плита ищется по коду классификатора, поэтому проверочную
    ///     геометрию надо ставить по её геометрии, а не по номеру/имени уровня.
    /// </remarks>
    private const double ExactMatchElevationToleranceMeters = 2.0;

    /// <summary>
    ///     Выбирает уровень активного документа для проверочного элемента по номеру этажа, имени уровня
    ///     и отметке проверяемого элемента (правила — в описании <see cref="TepActiveLevelSelector" />).
    /// </summary>
    /// <param name="levels">Уровни активного документа; пустой список — выбрать нечего.</param>
    /// <param name="floorNumber">Номер проверяемого этажа.</param>
    /// <param name="levelName">Имя уровня проверяемого элемента (у плиты из связи — имя уровня плиты); может отсутствовать.</param>
    /// <param name="targetElevationMeters">
    ///     Отметка проверяемого элемента, м (например, верх плиты КР); <see langword="null" /> — отметка
    ///     неизвестна, фолбэк по ближайшему уровню невозможен.
    /// </param>
    /// <param name="requireElevationAgreement">
    ///     Проверять отметку при точном совпадении номера/имени уровня. <see langword="true" /> — для
    ///     проверочных площадей и объёмов: геометрия ставится по фактической отметке плиты, даже если
    ///     одноимённый уровень сдвинут. <see langword="false" /> — для проверочных стен: они стоят на
    ///     самом уровне, высота у них по уровням, и смещение на верх плиты делало бы соседние стены
    ///     перекрывающимися (Revit откатывал транзакцию построения).
    /// </param>
    /// <returns>
    ///     Выбранный уровень со смещением или <see langword="null" />, если подходящего уровня нет.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="levels" /> — <see langword="null" />.</exception>
    public static TepActiveLevelChoice? Select(
        IReadOnlyList<TepActiveLevel> levels,
        int floorNumber,
        string? levelName,
        double? targetElevationMeters,
        bool requireElevationAgreement = true)
    {
        if (levels is null) throw new ArgumentNullException(nameof(levels));

        // Номер этажа — основной признак: параметр этажа пишет плагин LevelParameter по фактической
        // геометрии, и он единственный одинаков в активном документе и в связи. Но совпадению номера
        // верим, только если отметка элемента не противоречит уровню: иначе номер в имени уровня мог
        // быть отметкой («04 Этаж_+13.800» → 13), и проверочная площадь встала бы на чужой уровень.
        foreach (TepActiveLevel level in levels)
        {
            if (level.FloorNumber != floorNumber) continue;
            if (requireElevationAgreement && IsFarFromTarget(level, targetElevationMeters)) continue;
            return new TepActiveLevelChoice(level, 0, false);
        }

        // Имя уровня — запасной признак для документов, где параметр номера этажа у уровня не заполнен.
        // Проверка отметки та же: одноимённый уровень может быть сдвинут относительно геометрии.
        if (!string.IsNullOrWhiteSpace(levelName))
        {
            string wanted = levelName!.Trim();
            foreach (TepActiveLevel level in levels)
            {
                if (!string.Equals((level.Name ?? string.Empty).Trim(), wanted, StringComparison.Ordinal)) continue;
                if (requireElevationAgreement && IsFarFromTarget(level, targetElevationMeters)) continue;
                return new TepActiveLevelChoice(level, 0, false);
            }
        }

        if (targetElevationMeters is null || levels.Count == 0) return null;

        // Точного уровня нет (например, плита ПЧ из связи, а в активной модели только надземные
        // уровни) — ставим проверочную геометрию на ближайший уровень и смещаем её на разницу отметок.
        double target = targetElevationMeters.Value;
        TepActiveLevel? nearest = null;
        double nearestDistance = double.PositiveInfinity;
        foreach (TepActiveLevel level in levels)
        {
            double distance = Math.Abs(level.ElevationMeters - target);
            if (nearest is not null && !IsCloser(level, distance, nearest, nearestDistance)) continue;

            nearest = level;
            nearestDistance = distance;
        }

        return nearest is null
            ? null
            : new TepActiveLevelChoice(nearest, target - nearest.ElevationMeters, true);
    }

    /// <summary>
    ///     Отметка уровня расходится с отметкой проверяемого элемента больше допуска: совпадение
    ///     номера/имени уровня не считается точным, элемент ставится по своей геометрии.
    /// </summary>
    private static bool IsFarFromTarget(TepActiveLevel level, double? targetElevationMeters) =>
        targetElevationMeters is double target
        && Math.Abs(level.ElevationMeters - target) > ExactMatchElevationToleranceMeters;

    /// <summary>
    ///     Кандидат ближе к отметке проверяемого элемента; при равном расстоянии — ниже по отметке,
    ///     затем — с меньшим именем (<see cref="StringComparison.Ordinal" />). Правило делает выбор
    ///     независимым от порядка уровней в списке.
    /// </summary>
    private static bool IsCloser(
        TepActiveLevel candidate,
        double candidateDistance,
        TepActiveLevel current,
        double currentDistance)
    {
        if (candidateDistance < currentDistance) return true;
        if (candidateDistance > currentDistance) return false;

        int byElevation = candidate.ElevationMeters.CompareTo(current.ElevationMeters);
        if (byElevation != 0) return byElevation < 0;

        return string.CompareOrdinal(candidate.Name, current.Name) < 0;
    }
}
