using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Geometry;

/// <summary>
///     Источник, по которому построен контур этажа.
/// </summary>
public enum TepContourSource
{
    /// <summary>Контур не построен.</summary>
    None = 0,

    /// <summary>Объединение плит перекрытия/кровли и полос стен и панелей витража.</summary>
    SlabsAndWalls = 1,

    /// <summary>Только стены и панели витража (плит с контуром на этаже не найдено).</summary>
    Walls = 2,

    /// <summary>Только плиты перекрытия/кровли (стен и панелей витража с контуром на этаже не найдено).</summary>
    Slabs = 3
}

/// <summary>
///     Элемент модели, участвовавший в построении контура этажа: документ, id элемента и его вид.
///     Нужен Revit-слою, чтобы выделить в модели исходные элементы расчёта (плиты, стены и панели витража).
/// </summary>
public sealed class TepContourElement
{
    /// <summary>Создаёт описание исходного элемента контура.</summary>
    public TepContourElement(string documentKey, long elementId, TepElementKind kind)
    {
        DocumentKey = documentKey;
        ElementId = elementId;
        Kind = kind;
    }

    /// <summary>Ключ документа, в котором находится элемент.</summary>
    public string DocumentKey { get; }

    /// <summary>Id элемента в его документе.</summary>
    public long ElementId { get; }

    /// <summary>Вид элемента: плита перекрытия/кровли, стена или панель витража.</summary>
    public TepElementKind Kind { get; }
}

/// <summary>
///     Количество стен и панелей витража контура этажа по коду классификатора их типа — для проверочного
///     следа: видно, из каких элементов собран контур (например, только ж/б стены КР «08.01.03»).
/// </summary>
public sealed class TepWallCodeCount
{
    /// <summary>Создаёт запись «код → сколько элементов».</summary>
    /// <param name="code">Код классификатора типа или «—», если код у типа не заполнен.</param>
    /// <param name="count">Сколько стен и панелей с этим кодом участвуют в контуре этажа.</param>
    public TepWallCodeCount(string code, int count)
    {
        Code = code;
        Count = count;
    }

    /// <summary>Код классификатора типа стены/панели (или «—»).</summary>
    public string Code { get; }

    /// <summary>Число элементов с этим кодом.</summary>
    public int Count { get; }
}

/// <summary>
///     Контур ГНС одного этажа: площадь и периметр внешних границ, состав (плиты, стены и панели
///     витража) и документы-источники.
/// </summary>
public sealed class TepFloorContour
{
    /// <summary>Создаёт описание контура этажа.</summary>
    public TepFloorContour(
        int floorNumber,
        bool hasValue,
        double areaSquareMeters,
        double perimeterMeters,
        int outerContourCount,
        int holeCount,
        int slabCount,
        int wallCount,
        TepContourSource source,
        IReadOnlyList<string> documentKeys,
        string? note,
        IReadOnlyList<IReadOnlyList<TepPoint2>>? outerContours = null,
        IReadOnlyList<TepContourElement>? sourceElements = null,
        int foundationSlabCount = 0,
        IReadOnlyList<TepWallCodeCount>? wallTypeCodes = null,
        double platesAreaSquareMeters = 0,
        double? elevationMeters = null)
    {
        FloorNumber = floorNumber;
        HasValue = hasValue;
        AreaSquareMeters = areaSquareMeters;
        PerimeterMeters = perimeterMeters;
        OuterContourCount = outerContourCount;
        HoleCount = holeCount;
        SlabCount = slabCount;
        WallCount = wallCount;
        Source = source;
        DocumentKeys = documentKeys;
        Note = note;
        OuterContours = outerContours ?? Array.Empty<IReadOnlyList<TepPoint2>>();
        SourceElements = sourceElements ?? Array.Empty<TepContourElement>();
        FoundationSlabCount = foundationSlabCount;
        WallTypeCodes = wallTypeCodes ?? Array.Empty<TepWallCodeCount>();
        PlatesAreaSquareMeters = platesAreaSquareMeters;
        ElevationMeters = elevationMeters;
    }

    /// <summary>Номер этажа.</summary>
    public int FloorNumber { get; }

    /// <summary>Контур построен (есть внешние границы).</summary>
    public bool HasValue { get; }

    /// <summary>Площадь внутри внешнего контура, м².</summary>
    public double AreaSquareMeters { get; }

    /// <summary>Длина внешнего контура, м.</summary>
    public double PerimeterMeters { get; }

    /// <summary>Количество внешних контуров.</summary>
    public int OuterContourCount { get; }

    /// <summary>Количество внутренних контуров (дворы, атриумы).</summary>
    public int HoleCount { get; }

    /// <summary>Плит перекрытия/кровли, участвовавших в объединении.</summary>
    public int SlabCount { get; }

    /// <summary>Стен и панелей витража, участвовавших в объединении.</summary>
    public int WallCount { get; }

    /// <summary>Источник контура.</summary>
    public TepContourSource Source { get; }

    /// <summary>Документы, из которых взяты элементы контура.</summary>
    public IReadOnlyList<string> DocumentKeys { get; }

    /// <summary>Примечание к контуру (почему построен только по стенам/панелям или только по плитам).</summary>
    public string? Note { get; }

    /// <summary>Внешние контуры этажа в метрах — по ним создаётся проверочное перекрытие.</summary>
    public IReadOnlyList<IReadOnlyList<TepPoint2>> OuterContours { get; }

    /// <summary>
    ///     Элементы модели (плиты перекрытия/кровли, фундаментные плиты, стены и панели витража), из
    ///     которых построен контур: по ним плагин выделяет в модели исходные элементы расчёта.
    /// </summary>
    public IReadOnlyList<TepContourElement> SourceElements { get; }

    /// <summary>
    ///     Из скольких фундаментных плит (тип с кодом «Код фундаментной плиты», по умолчанию 08.01.01)
    ///     построен контур: у подземных этажей фундаментная плита входит в контур, чтобы площадь
    ///     подземной части считалась до неё включительно.
    /// </summary>
    public int FoundationSlabCount { get; }

    /// <summary>Стены и панели витража контура по коду классификатора их типа — для проверочного следа.</summary>
    public IReadOnlyList<TepWallCodeCount> WallTypeCodes { get; }

    /// <summary>
    ///     Площадь перекрытий этажа, м²: объединение контуров плит перекрытия/кровли и фундаментной
    ///     плиты этажа без полос стен и панелей витража. Используется позициями 4/5 «Площадь НЧ/ПЧ (суммарная по этажам)»:
    ///     там суммируются площади перекрытий, а не контура ГНС со стенами и панелями.
    /// </summary>
    public double PlatesAreaSquareMeters { get; }

    /// <summary>
    ///     Отметка этажа (верх плиты), м; <see langword="null" /> — неизвестна. Нужна проверочной
    ///     площади: если уровня этажа в активном документе нет, проверочное перекрытие ставится на
    ///     ближайший уровень со смещением на разницу отметок.
    /// </summary>
    public double? ElevationMeters { get; }

    /// <summary>Текст источника для проверочной таблицы.</summary>
    public string SourceText
    {
        get
        {
            switch (Source)
            {
                case TepContourSource.SlabsAndWalls: return "плиты + стены/панели";
                case TepContourSource.Walls: return "только стены/панели";
                case TepContourSource.Slabs: return "только плиты";
                default: return "—";
            }
        }
    }
}

/// <summary>
///     Геометрия этажей: контуры ГНС строятся по снимку модели объединением полигонов плит, фундаментной
///     плиты, стен и панелей витража (см. <see cref="TepContourUnion" />). Контуры считаются лениво и
///     кэшируются на прогон.
/// </summary>
public sealed class TepFloorGeometry
{
    private const double BandOverlapMeters = 0.1;

    /// <summary>Код типа без заполненного классификатора в проверочной таблице.</summary>
    private const string WallCodeMissing = "—";

    private readonly TepModelSnapshot _snapshot;
    private readonly TepFloorMap _floors;
    private readonly TepSettings _settings;
    private readonly Dictionary<int, TepFloorContour> _cache = new();
    private readonly Dictionary<string, int> _documentOrder;

    /// <summary>Создаёт геометрию этажей.</summary>
    public TepFloorGeometry(TepModelSnapshot snapshot, TepFloorMap floors, TepSettings settings)
    {
        _snapshot = snapshot;
        _floors = floors;
        _settings = settings;
        _documentOrder = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < snapshot.Documents.Count; index++)
        {
            _documentOrder[snapshot.Documents[index].Key] = index;
        }
    }

    /// <summary>
    ///     Номера этажей, для которых имеет смысл строить контур: этажи из карты этажей и этажи,
    ///     встретившиеся у элементов.
    /// </summary>
    public IReadOnlyList<int> KnownFloors
    {
        get
        {
            var numbers = new SortedSet<int>(_floors.ElementFloorNumbers);
            foreach (TepFloor floor in _floors.Floors) numbers.Add(floor.Number);
            return numbers.ToList();
        }
    }

    /// <summary>
    ///     Возвращает контур этажа; вычисляет его при первом обращении.
    /// </summary>
    public TepFloorContour GetContour(int floorNumber)
    {
        if (_cache.TryGetValue(floorNumber, out TepFloorContour? cached)) return cached;

        TepFloorContour contour = BuildContour(floorNumber);
        _cache[floorNumber] = contour;
        return contour;
    }

    /// <summary>
    ///     Этажи, для которых построен контур (есть значение), в порядке возрастания номера.
    /// </summary>
    public IReadOnlyList<TepFloorContour> Contours => KnownFloors
        .Select(GetContour)
        .Where(contour => contour.HasValue)
        .ToList();

    private TepFloorContour BuildContour(int floorNumber)
    {
        TepFloor? floor = _floors.Find(floorNumber);
        double? bandLow = floor?.ElevationMeters;
        double? bandHigh = bandLow is null ? null : _floors.GetNextElevation(floorNumber);

        var slabs = new List<TepElementRecord>();
        var walls = new List<TepElementRecord>();
        var wallCodes = new Dictionary<string, int>(StringComparer.Ordinal);
        var foundationSlabs = 0;
        foreach (TepElementRecord element in _snapshot.Elements)
        {
            if (element.Footprint is null || element.Footprint.Count < 3) continue;

            // Плиты: перекрытия, кровля и фундаментная плита (по коду классификатора её типа) —
            // внешний контур здания или его части. ФП входит в контур подземного этажа, поэтому
            // площадь подземной части считается до фундаментной плиты включительно.
            if (element.Kind == TepElementKind.Floor || element.Kind == TepElementKind.Roof
                || (element.Kind == TepElementKind.FoundationSlab && IsFoundationSlabCode(element.TypeCode)))
            {
                if (BelongsToFloor(element, floorNumber, bandLow, bandHigh, tolerance: 0.3))
                {
                    slabs.Add(element);
                    if (element.Kind == TepElementKind.FoundationSlab) foundationSlabs++;
                }

                continue;
            }

            // Стены и панели витража: полосы/проекции по кодам классификатора для этой части здания
            // (у ПЧ — ж/б стены КР, у НЧ — фасад: стены и панели витража с кодом 11.0), чтобы стены
            // котлована (СВГ) и прочие не расширяли контур ГНС. Перегородки/трассировка дополнительно
            // исключаются настройкой «Исключаемые коды стен».
            if ((element.Kind == TepElementKind.Wall || element.Kind == TepElementKind.CurtainPanel)
                && TepWallCodeFilter.IsIncluded(element.TypeCode, floorNumber, _settings))
            {
                if (!BelongsToFloor(element, floorNumber, bandLow, bandHigh, tolerance: BandOverlapMeters)) continue;

                walls.Add(element);
                string code = string.IsNullOrWhiteSpace(element.TypeCode) ? WallCodeMissing : element.TypeCode!.Trim();
                wallCodes[code] = wallCodes.TryGetValue(code, out int count) ? count + 1 : 1;
            }
        }

        var polygons = new List<IReadOnlyList<TepPoint2>>(slabs.Count + walls.Count);
        foreach (TepElementRecord element in slabs) polygons.Add(element.Footprint!);
        foreach (TepElementRecord element in walls) polygons.Add(element.Footprint!);

        // Площадь перекрытий этажа — без полос стен: по ней считаются позиции 4/5 «Площадь НЧ/ПЧ
        // (суммарная по этажам)». Объединение (а не сумма) — чтобы перекрывающиеся плиты не считались дважды.
        double platesArea = 0;
        if (slabs.Count > 0)
        {
            var platePolygons = new List<IReadOnlyList<TepPoint2>>(slabs.Count);
            foreach (TepElementRecord element in slabs) platePolygons.Add(element.Footprint!);
            platesArea = TepContourUnion.Union(platePolygons, 0, 0).AreaSquareMeters;
        }

        if (polygons.Count == 0)
        {
            return new TepFloorContour(
                floorNumber, false, 0, 0, 0, 0, slabs.Count, walls.Count, TepContourSource.None,
                Array.Empty<string>(),
                "На этаже не найдено плит, стен или панелей витража с контуром в плане — проверьте параметр этажа и геометрию модели.",
                foundationSlabCount: foundationSlabs,
                wallTypeCodes: WallCodesOf(wallCodes),
                platesAreaSquareMeters: platesArea);
        }

        TepContourUnionResult union = TepContourUnion.Union(
            polygons, _settings.ContourGapClosingMeters, _settings.MinimumContourAreaSquareMeters);

        if (union.OuterContourCount == 0)
        {
            return new TepFloorContour(
                floorNumber, false, 0, 0, 0, union.HoleCount, slabs.Count, walls.Count, TepContourSource.None,
                Array.Empty<string>(),
                "Объединение контуров не дало внешней границы (контуры слишком малы или вырождены).",
                foundationSlabCount: foundationSlabs,
                wallTypeCodes: WallCodesOf(wallCodes),
                platesAreaSquareMeters: platesArea);
        }

        TepContourSource source;
        string? note = null;
        if (slabs.Count > 0 && walls.Count > 0)
        {
            source = TepContourSource.SlabsAndWalls;
        }
        else if (walls.Count > 0)
        {
            source = TepContourSource.Walls;
            note = "Плиты перекрытия/кровли и фундаментная плита на этаже не найдены — контур построен только по стенам и панелям витража.";
        }
        else
        {
            source = TepContourSource.Slabs;
            note = "Стены и панели витража на этаже не найдены — контур построен только по плитам.";
        }

        var documents = slabs.Concat(walls)
            .Select(element => element.DocumentKey)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(key => _documentOrder.TryGetValue(key, out int order) ? order : int.MaxValue)
            .ToList();

        var sourceElements = new List<TepContourElement>(slabs.Count + walls.Count);
        foreach (TepElementRecord element in slabs)
            sourceElements.Add(new TepContourElement(element.DocumentKey, element.ElementId, element.Kind));
        foreach (TepElementRecord element in walls)
            sourceElements.Add(new TepContourElement(element.DocumentKey, element.ElementId, element.Kind));

        return new TepFloorContour(
            floorNumber, true, union.AreaSquareMeters, union.PerimeterMeters, union.OuterContourCount,
            union.HoleCount, slabs.Count, walls.Count, source, documents, note, union.OuterContours, sourceElements,
            foundationSlabs, WallCodesOf(wallCodes), platesArea);
    }

    /// <summary>
    ///     Элемент относится к этажу: по параметру номера этажа, а если он не заполнен — по перекрытию
    ///     полосы высот между уровнем этажа и следующим уровнем.
    /// </summary>
    private bool BelongsToFloor(
        TepElementRecord element,
        int floorNumber,
        double? bandLow,
        double? bandHigh,
        double tolerance)
    {
        if (element.FloorNumber is int assigned) return assigned == floorNumber;

        if (bandLow is null || element.MinZMeters is null || element.MaxZMeters is null) return false;

        double low = bandLow.Value;
        double high = bandHigh ?? double.PositiveInfinity;
        double overlap = Math.Min(element.MaxZMeters.Value, high) - Math.Max(element.MinZMeters.Value, low);
        return overlap > tolerance;
    }

    /// <summary>Сводка стен и панелей витража контура по кодам: от частых к редким.</summary>
    private static IReadOnlyList<TepWallCodeCount> WallCodesOf(Dictionary<string, int> counts) =>
        counts
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new TepWallCodeCount(pair.Key, pair.Value))
            .ToList();

    /// <summary>Тип — фундаментная плита с кодом классификатора из настроек (по умолчанию 08.01.01).</summary>
    private bool IsFoundationSlabCode(string? typeCode)
    {
        string code = _settings.FoundationSlabTypeCode;
        if (string.IsNullOrWhiteSpace(typeCode) || string.IsNullOrWhiteSpace(code)) return false;

        return string.Equals(typeCode!.Trim(), code.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
