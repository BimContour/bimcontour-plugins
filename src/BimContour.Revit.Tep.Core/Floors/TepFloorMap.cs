using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Core.Floors;

/// <summary>
///     Этаж расчёта: номер, отметка и уровни, из которых она получена.
/// </summary>
public sealed class TepFloor
{
    /// <summary>
    ///     Создаёт описание этажа.
    /// </summary>
    /// <param name="number">Номер этажа (может быть отрицательным).</param>
    /// <param name="elevationMeters">Отметка уровня этажа в метрах, если найдена.</param>
    /// <param name="levelName">Имя уровня, из которого взята отметка.</param>
    /// <param name="documentKey">Документ уровня.</param>
    public TepFloor(int number, double? elevationMeters, string? levelName, string? documentKey)
    {
        Number = number;
        ElevationMeters = elevationMeters;
        LevelName = levelName;
        DocumentKey = documentKey;
    }

    /// <summary>Номер этажа.</summary>
    public int Number { get; }

    /// <summary>Отметка этажа (уровня), м.</summary>
    public double? ElevationMeters { get; }

    /// <summary>Имя уровня.</summary>
    public string? LevelName { get; }

    /// <summary>Документ уровня.</summary>
    public string? DocumentKey { get; }

    /// <summary>Этаж надземной части.</summary>
    public bool IsAboveGround => Number > 0;

    /// <summary>Этаж подземной части.</summary>
    public bool IsUnderground => Number < 0;
}

/// <summary>
///     Карта этажей прогона: номера этажей из параметра Demo_Номер этажа и их отметки из уровней Revit.
///     Высота этажа считается отдельно — по перекрытиям КР (см. <see cref="TepFloorHeights" />).
/// </summary>
public sealed class TepFloorMap
{
    /// <summary>Допуск сравнения отметок уровней, м: уровень считается выше только на большую величину.</summary>
    private const double ElevationToleranceMeters = 0.001;

    private readonly Dictionary<int, TepFloor> _floors;
    private readonly IReadOnlyList<TepLevelInfo> _levels;

    private TepFloorMap(
        Dictionary<int, TepFloor> floors,
        IReadOnlyList<int> elementFloorNumbers,
        IReadOnlyList<TepLevelInfo> levels)
    {
        _floors = floors;
        ElementFloorNumbers = elementFloorNumbers;
        _levels = levels;
    }

    /// <summary>Этажи, для которых есть отметка уровня, по возрастанию номера.</summary>
    public IReadOnlyList<TepFloor> Floors => _floors.Values.OrderBy(f => f.Number).ToList();

    /// <summary>Номера этажей, встретившиеся у элементов модели (по параметру этажа), по возрастанию.</summary>
    public IReadOnlyList<int> ElementFloorNumbers { get; }

    /// <summary>Находит этаж по номеру.</summary>
    public TepFloor? Find(int number) => _floors.TryGetValue(number, out TepFloor? floor) ? floor : null;

    /// <summary>
    ///     Отметка следующего уровня «вверх»: для этажа N это уровень N+1; для -1 это 0,000 (1-й этаж).
    ///     У верхнего этажа следующего по номеру уровня нет — берётся ближайший уровень выше по отметке
    ///     (кровля, парапет), иначе высота остаётся неизвестной.
    /// </summary>
    public double? GetNextElevation(int number)
    {
        if (number == -1) return Find(1)?.ElevationMeters;

        if (Find(number + 1)?.ElevationMeters is double nextByNumber) return nextByNumber;

        // Верхний этаж: в Revit выше него обычно лежит кровля с неуровневым именем («Кровля_+91.800»),
        // номер этажа из такого имени не разбирается — уровня N+1 в карте нет. Методика позиции 12
        // говорит «расстояние до следующего уровня Revit», поэтому берётся ближайший уровень выше
        // отметки этажа в том же документе (в связях отметки уровней — своя система координат).
        TepFloor? floor = Find(number);
        if (floor?.ElevationMeters is not double current) return null;
        return FindNextLevelAbove(floor.DocumentKey, current);
    }

    /// <summary>
    ///     Ближайшая отметка уровня выше заданной в документе этажа; <see langword="null" />, если
    ///     уровня выше нет.
    /// </summary>
    private double? FindNextLevelAbove(string? documentKey, double elevationMeters)
    {
        double? nearest = null;
        foreach (TepLevelInfo level in _levels)
        {
            if (level.ElevationMeters is not double candidate) continue;
            if (candidate <= elevationMeters + ElevationToleranceMeters) continue;
            if (documentKey is not null && !string.Equals(level.DocumentKey, documentKey, StringComparison.Ordinal)) continue;
            if (nearest is null || candidate < nearest.Value) nearest = candidate;
        }

        return nearest;
    }

    /// <summary>
    ///     Создаёт карту этажей из снимка модели и настроек.
    /// </summary>
    public static TepFloorMap Build(TepModelSnapshot snapshot, Settings.TepSettings settings)
    {
        var byFloor = new Dictionary<int, TepFloor>();
        var elementFloors = new SortedSet<int>();

        // 1. Номера этажей по параметру элементов — источник состава этажей.
        foreach (TepElementRecord element in snapshot.Elements)
        {
            if (element.FloorNumber is int number) elementFloors.Add(number);
        }

        // 2. Отметки этажей из уровней: сначала параметр уровня, затем имя уровня.
        foreach (TepLevelInfo level in snapshot.Levels)
        {
            int? number = level.FloorNumber ?? FloorNumberParser.ParseLevelName(level.Name);
            if (number is null) continue;
            if (level.ElevationMeters is null) continue;
            if (byFloor.TryGetValue(number.Value, out TepFloor? existing))
            {
                // Дубликаты уровней в связях: приоритет у документа, который идёт раньше (активный — первым),
                // но если отметки расходятся, оставляем первый и не перезаписываем.
                if (existing.ElevationMeters is not null) continue;
            }

            byFloor[number.Value] = new TepFloor(number.Value, level.ElevationMeters, level.Name, level.DocumentKey);
        }

        // 3. Этажи, которые есть у элементов, но без уровня, — без отметки (нужны для подсчёта количества).
        foreach (int number in elementFloors)
        {
            if (!byFloor.ContainsKey(number)) byFloor[number] = new TepFloor(number, null, null, null);
        }

        // Уровни без номера этажа (кровля, парапет) в карту этажей не входят, но нужны как «следующий
        // уровень выше» для верхнего этажа — поэтому запоминаются отдельно.
        return new TepFloorMap(byFloor, elementFloors.ToList(), snapshot.Levels.ToList());
    }

    /// <summary>
    ///     Количество строк проверки «этаж → элементы» по указанному предикату.
    /// </summary>
    public static IReadOnlyList<string[]> BuildElementFloorRows(
        TepModelSnapshot snapshot,
        IReadOnlyList<TepDocumentInfo> documents,
        Func<TepElementRecord, bool> predicate)
    {
        var docTitles = documents.ToDictionary(d => d.Key, d => d.Title, StringComparer.Ordinal);
        return snapshot.Elements
            .Where(predicate)
            .Where(e => e.FloorNumber is not null)
            .GroupBy(e => e.FloorNumber!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new[]
            {
                FloorNumberParser.Format(g.Key),
                g.Select(e => docTitles.TryGetValue(e.DocumentKey, out string? title) ? title : e.DocumentKey).Distinct(StringComparer.Ordinal).Count().ToString(),
                g.Count().ToString()
            })
            .ToList();
    }
}
