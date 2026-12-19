using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Geometry;

/// <summary>
///     Плита КР, вошедшая в плиту этажа: документ и id элемента, площадь, корпус и контур в плане.
/// </summary>
public sealed class TepSlabPlateMember
{
    /// <summary>Создаёт участника плиты этажа.</summary>
    /// <param name="documentKey">Ключ документа, из которого взята плита.</param>
    /// <param name="elementId">Id плиты КР в её документе.</param>
    /// <param name="areaSquareMeters">Площадь плиты, м².</param>
    /// <param name="footprint">Контур плиты в плане, м; может отсутствовать.</param>
    /// <param name="corpus">Корпус плиты; может быть <see langword="null" />.</param>
    /// <param name="topZMeters">Верхняя отметка плиты, м; может отсутствовать.</param>
    public TepSlabPlateMember(
        string documentKey,
        long elementId,
        double areaSquareMeters,
        IReadOnlyList<TepPoint2>? footprint,
        string? corpus,
        double? topZMeters)
    {
        DocumentKey = documentKey;
        ElementId = elementId;
        AreaSquareMeters = areaSquareMeters;
        Footprint = footprint;
        Corpus = corpus;
        TopZMeters = topZMeters;
    }

    /// <summary>Ключ документа, из которого взята плита.</summary>
    public string DocumentKey { get; }

    /// <summary>Id плиты КР в её документе.</summary>
    public long ElementId { get; }

    /// <summary>Площадь плиты, м².</summary>
    public double AreaSquareMeters { get; }

    /// <summary>Контур плиты в плане, м; может отсутствовать.</summary>
    public IReadOnlyList<TepPoint2>? Footprint { get; }

    /// <summary>Корпус плиты; может быть <see langword="null" />.</summary>
    public string? Corpus { get; }

    /// <summary>Верхняя отметка плиты, м; может отсутствовать.</summary>
    public double? TopZMeters { get; }
}

/// <summary>
///     Плита КР этажа: одна плита перекрытия или несколько плит на одной отметке верха, стоящих
///     вплотную или с малым зазором и образующих один внешний контур. Площадь объединённой плиты —
///     сумма площадей плит, периметр — длина внешнего контура объединения.
/// </summary>
public sealed class TepSlabPlate
{
    /// <summary>Создаёт плиту этажа.</summary>
    /// <param name="floorNumber">Номер этажа, на уровне которого находится плита.</param>
    /// <param name="members">Плиты КР, вошедшие в плиту этажа, по возрастанию id.</param>
    /// <param name="anchor">Плита-основа: наибольшая по площади, задаёт уровень и отметку верха.</param>
    /// <param name="areaSquareMeters">Площадь плиты этажа, м² (сумма площадей участников).</param>
    /// <param name="perimeterMeters">
    ///     Периметр внешнего контура объединения, м; для одиночной плиты не измеряется и равен 0.
    /// </param>
    /// <param name="outerContours">Внешние контуры объединения в метрах; у одиночной плиты — её контур.</param>
    /// <param name="levelName">Имя уровня плиты-основы; может отсутствовать.</param>
    /// <param name="topZMeters">Верхняя отметка плиты-основы, м; может отсутствовать.</param>
    /// <param name="outerContourAreaSquareMeters">
    ///     Площадь по внешнему контуру объединения, м² — без отверстий и внутренних вырезов;
    ///     по ней считается строительный объём. <see langword="null" /> — равна площади плиты.
    /// </param>
    public TepSlabPlate(
        int floorNumber,
        IReadOnlyList<TepSlabPlateMember> members,
        TepSlabPlateMember anchor,
        double areaSquareMeters,
        double perimeterMeters,
        IReadOnlyList<IReadOnlyList<TepPoint2>>? outerContours,
        string? levelName,
        double? topZMeters,
        double? outerContourAreaSquareMeters = null)
    {
        FloorNumber = floorNumber;
        Members = members ?? Array.Empty<TepSlabPlateMember>();
        Anchor = anchor;
        AreaSquareMeters = areaSquareMeters;
        PerimeterMeters = perimeterMeters;
        OuterContours = outerContours ?? Array.Empty<IReadOnlyList<TepPoint2>>();
        LevelName = levelName;
        TopZMeters = topZMeters;
        OuterContourAreaSquareMeters = outerContourAreaSquareMeters ?? areaSquareMeters;
    }

    /// <summary>Номер этажа, на уровне которого находится плита.</summary>
    public int FloorNumber { get; }

    /// <summary>Плиты КР, вошедшие в плиту этажа, по возрастанию id.</summary>
    public IReadOnlyList<TepSlabPlateMember> Members { get; }

    /// <summary>Плита-основа: наибольшая по площади, задаёт уровень и отметку верха.</summary>
    public TepSlabPlateMember Anchor { get; }

    /// <summary>Площадь плиты этажа, м² (сумма площадей участников).</summary>
    public double AreaSquareMeters { get; }

    /// <summary>
    ///     Периметр внешнего контура объединения, м; для одиночной плиты не измеряется и равен 0 —
    ///     Revit-слой измеряет его точной стеной по живой геометрии плиты.
    /// </summary>
    public double PerimeterMeters { get; }

    /// <summary>Внешние контуры объединения в метрах; у одиночной плиты — её контур в плане.</summary>
    public IReadOnlyList<IReadOnlyList<TepPoint2>> OuterContours { get; }

    /// <summary>
    ///     Площадь по внешнему контуру объединения, м²: отверстия и внутренние вырезы не вычитаются.
    ///     По ней считается строительный объём этажа (в отличие от <see cref="AreaSquareMeters" /> —
    ///     площади плиты по Revit).
    /// </summary>
    public double OuterContourAreaSquareMeters { get; }

    /// <summary>Плита этажа объединяет несколько плит КР.</summary>
    public bool IsMerged => Members.Count > 1;

    /// <summary>Имя уровня плиты-основы; может отсутствовать.</summary>
    public string? LevelName { get; }

    /// <summary>Верхняя отметка плиты-основы, м; может отсутствовать.</summary>
    public double? TopZMeters { get; }
}

/// <summary>
///     Выбор плиты КР этажа из снимка модели. Плитой этажа считается наибольшая плита перекрытия КР
///     (код <see cref="TepSettings.FloorSlabTypeCode" />) уровня, к которой присоединяются остальные
///     плиты того же уровня, если они стоят на той же отметке верха, не перекрывают её в плане и
///     объединяются с ней в один внешний контур. Перекрывающиеся в плане плиты (локальные утолщения)
///     не присоединяются — площадь была бы посчитана дважды. На нижнем подземном этаже плитой этажа
///     служит фундаментная плита (код <see cref="TepSettings.FoundationSlabTypeCode" />), а в подземной
///     части к плите уровня присоединяются зоны с другой отметкой верха, если они не перекрываются
///     в плане (уровни разных корпусов могут стоять на разных отметках).
/// </summary>
public static class TepSlabPlateSelector
{
    /// <summary>Допуск совпадения верхних отметок плит, м: плиты одной отметки считаются одной плитой.</summary>
    private const double TopElevationToleranceMeters = 0.02;

    /// <summary>
    ///     Предельная площадь пересечения плиты с плитой этажа, м²: большая площадь означает
    ///     перекрывающуюся плиту (утолщение), а не соседнюю.
    /// </summary>
    private const double MaximumMergeOverlapSquareMeters = 0.25;

    /// <summary>Допуск сравнения площадей объединения, м²: меньше — площадь не выросла.</summary>
    private const double AreaEpsilonSquareMeters = 0.000001;

    /// <summary>
    ///     Допуск «верх плиты у своего уровня», м: плита, чья верхняя отметка дальше от отметки её
    ///     уровня, плитой этажа не считается (на нижнем подземном этаже её подменяет фундаментная плита).
    /// </summary>
    private const double PlausiblePlateLevelOffsetMeters = 2.0;

    /// <summary>
    ///     Выбирает плиты КР по номерам этажей: для каждого этажа с плитами КР — одна плита этажа.
    /// </summary>
    /// <param name="snapshot">Снимок модели с плитами перекрытия и их контурами в плане.</param>
    /// <param name="settings">Настройки расчёта: код перекрытия КР и замыкание щелей контура.</param>
    /// <param name="floorNumbers">Номера этажей, по которым выбираются плиты.</param>
    /// <returns>Плиты этажей в порядке переданных номеров; этажи без плит КР пропускаются.</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="snapshot" />, <paramref name="settings" /> или <paramref name="floorNumbers" /> —
    ///     <see langword="null" />.
    /// </exception>
    public static IReadOnlyList<TepSlabPlate> Select(
        TepModelSnapshot snapshot,
        TepSettings settings,
        IReadOnlyList<int> floorNumbers)
    {
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (floorNumbers is null) throw new ArgumentNullException(nameof(floorNumbers));

        var plates = new List<TepSlabPlate>(floorNumbers.Count);
        string slabCode = (settings.FloorSlabTypeCode ?? string.Empty).Trim();
        string foundationCode = (settings.FoundationSlabTypeCode ?? string.Empty).Trim();
        if (slabCode.Length == 0 && foundationCode.Length == 0) return plates;

        // Самый нижний подземный этаж: его плита основания — фундаментная плита (код 08.01.01),
        // даже если на этаже есть плита КР (код 08.01.07). Иначе мелкая плита КР, вынесенная
        // наверх (ревит-уровень одного этажа, а верх — как у вышележащего), может подменить ФП
        // и исказить объём ПЧ (позиция 14).
        int? lowestUndergroundFloor = null;
        foreach (int floorNumber in floorNumbers)
        {
            if (floorNumber >= 0) continue;
            if (lowestUndergroundFloor is null || floorNumber < lowestUndergroundFloor.Value)
                lowestUndergroundFloor = floorNumber;
        }

        var processedFloors = new HashSet<int>();
        foreach (int floorNumber in floorNumbers)
        {
            if (!processedFloors.Add(floorNumber)) continue;
            bool underground = floorNumber < 0;

            TepSlabPlate? plate;
            if (floorNumber == lowestUndergroundFloor && slabCode.Length > 0 && foundationCode.Length > 0)
            {
                TepSlabPlate? foundationPlate = SelectFloorPlate(
                    snapshot, settings, foundationCode, floorNumber, allowFoundationKind: true, mergeDisjointTopGroups: underground);
                TepSlabPlate? slabPlate = SelectFloorPlate(
                    snapshot, settings, slabCode, floorNumber, allowFoundationKind: false, mergeDisjointTopGroups: underground);
                plate = LargerPlate(foundationPlate, slabPlate);
                // Правдоподобная плита КР (её верх у своего уровня, а не вынесен на этаж выше) остаётся
                // плитой этажа: ФП подменяет её только когда плита КР не читается как плита этого этажа.
                if (plate is not null && ReferenceEquals(plate, foundationPlate) && slabPlate is not null
                    && IsPlausibleFloorPlate(snapshot, slabPlate))
                {
                    plate = slabPlate;
                }
            }
            else
            {
                // Плита этажа — перекрытие КР (код 08.01.07); на нижнем подземном этаже перекрытия может
                // не быть — тогда плитой этажа служит фундаментная плита (код 08.01.01).
                plate = slabCode.Length == 0
                    ? null
                    : SelectFloorPlate(snapshot, settings, slabCode, floorNumber, allowFoundationKind: false, mergeDisjointTopGroups: underground);
                if (plate is null && foundationCode.Length > 0)
                {
                    plate = SelectFloorPlate(snapshot, settings, foundationCode, floorNumber, allowFoundationKind: true, mergeDisjointTopGroups: underground);
                }
            }

            if (plate is not null) plates.Add(plate);
        }

        return plates;
    }

    /// <summary>Из двух вариантов плиты этажа выбирает большую по площади (может быть <see langword="null" />).</summary>
    private static TepSlabPlate? LargerPlate(TepSlabPlate? first, TepSlabPlate? second)
    {
        if (first is null) return second;
        if (second is null) return first;
        return second.AreaSquareMeters > first.AreaSquareMeters ? second : first;
    }

    /// <summary>
    ///     Плита КР читается как плита своего этажа: её верхняя отметка не вынесена от отметки её
    ///     уровня дальше допуска (2 м — как при размещении проверочной геометрии). Плита, лежащая
    ///     на уровне нижнего подземного этажа, а верхом — на верхней отметке вышележащего,
    ///     плитой этажа не считается, и вместо неё берётся фундаментная плита. Не прочитанные
    ///     отметки подмену не разрешают.
    /// </summary>
    private static bool IsPlausibleFloorPlate(TepModelSnapshot snapshot, TepSlabPlate plate)
    {
        if (plate.TopZMeters is not double top) return true;
        double? levelElevation = FindLevelElevation(snapshot, plate.LevelName);
        if (levelElevation is not double elevation) return true;
        return Math.Abs(top - elevation) <= PlausiblePlateLevelOffsetMeters;
    }

    /// <summary>Отметка уровня по имени (первое совпадение среди уровней снимка), м; иначе <see langword="null" />.</summary>
    private static double? FindLevelElevation(TepModelSnapshot snapshot, string? levelName)
    {
        if (string.IsNullOrWhiteSpace(levelName)) return null;
        foreach (TepLevelInfo level in snapshot.Levels)
        {
            if (!string.Equals(level.Name, levelName, StringComparison.Ordinal)) continue;
            if (level.ElevationMeters is double elevation) return elevation;
        }

        return null;
    }

    /// <summary>Плита одного этажа: наибольшая плита уровня и присоединённые к ней соседние плиты.</summary>
    /// <param name="snapshot">Снимок модели.</param>
    /// <param name="settings">Настройки расчёта.</param>
    /// <param name="typeCode">Код классификатора типа плиты, по которому отбираются кандидаты.</param>
    /// <param name="floorNumber">Номер этажа.</param>
    /// <param name="allowFoundationKind">
    ///     <see langword="true" /> — принимать и плиты категории «Фундамент несущей конструкции»
    ///     (<see cref="TepElementKind.FoundationSlab" />), и перекрытия с кодом ФП; иначе — только перекрытия.
    /// </param>
    /// <param name="mergeDisjointTopGroups">
    ///     <see langword="true" /> — присоединять к плите этажа зоны уровня с другой отметкой верха, если они
    ///     не перекрываются в плане (подземная часть с разными семействами уровней корпусов: −5,400
    ///     и −4,950). Для надземных этажей режим выключен — там плиты другой отметки верха считаются
    ///     отдельными элементами (утолщения, площадки), и поведение прежнее.
    /// </param>
    private static TepSlabPlate? SelectFloorPlate(
        TepModelSnapshot snapshot,
        TepSettings settings,
        string typeCode,
        int floorNumber,
        bool allowFoundationKind,
        bool mergeDisjointTopGroups)
    {
        List<TepElementRecord> candidates = snapshot.Elements
            .Where(element => IsPlateKind(element.Kind, allowFoundationKind))
            .Where(element => string.Equals((element.TypeCode ?? string.Empty).Trim(), typeCode, StringComparison.OrdinalIgnoreCase))
            .Where(element => BelongsToFloor(element, floorNumber))
            .OrderByDescending(element => element.AreaSquareMeters ?? 0)
            .ToList();
        if (candidates.Count == 0) return null;

        TepElementRecord anchor = candidates[0];
        TepSlabPlateMember anchorMember = ToMember(anchor);
        var members = new List<TepSlabPlateMember> { anchorMember };
        var memberFootprints = new List<IReadOnlyList<TepPoint2>>();
        IReadOnlyList<TepPoint2>? anchorFootprint = anchorMember.Footprint;
        if (anchorFootprint is not null && anchorFootprint.Count >= 3) memberFootprints.Add(anchorFootprint);

        TepContourUnionResult union = memberFootprints.Count == 0
            ? TepContourUnionResult.Empty
            : TepContourUnion.Union(memberFootprints, settings.ContourGapClosingMeters, settings.MinimumContourAreaSquareMeters);

        if (memberFootprints.Count > 0)
        {
            for (var index = 1; index < candidates.Count; index++)
            {
                TepElementRecord candidate = candidates[index];
                IReadOnlyList<TepPoint2>? footprint = candidate.Footprint;
                if (footprint is null || footprint.Count < 3) continue;

                // Отметки верха не прочитаны — плиту не присоединяем (прежнее правило).
                if (candidate.MaxZMeters is not double candidateTop || anchor.MaxZMeters is not double anchorTop) continue;
                bool sameTop = Math.Abs(candidateTop - anchorTop) <= TopElevationToleranceMeters;
                if (!sameTop && !mergeDisjointTopGroups) continue;

                if (OverlapsAcceptedPlate(footprint, members)) continue;

                var mergedFootprints = new List<IReadOnlyList<TepPoint2>>(memberFootprints.Count + 1);
                mergedFootprints.AddRange(memberFootprints);
                mergedFootprints.Add(footprint);
                TepContourUnionResult merged = TepContourUnion.Union(
                    mergedFootprints, settings.ContourGapClosingMeters, settings.MinimumContourAreaSquareMeters);

                // Плита меньше порога шума контура отбрасывается объединением и не входит в контур плиты
                // этажа: площадь объединения с ней не растёт, и далёкий «ошмёток» не присоединяется.
                if (merged.AreaSquareMeters <= union.AreaSquareMeters + AreaEpsilonSquareMeters) continue;
                // Плита той же отметки верха присоединяется, только если не добавляет отдельный внешний
                // контур (стоит вплотную или в радиусе замыкания щелей). Плита другой отметки верха —
                // отдельная зона уровня: её контур тоже входит в периметр плиты этажа.
                if (sameTop && merged.OuterContourCount != union.OuterContourCount) continue;

                members.Add(ToMember(candidate));
                memberFootprints.Add(footprint);
                union = merged;
            }
        }

        members.Sort((first, second) => first.ElementId.CompareTo(second.ElementId));
        TepSlabPlateMember plateAnchor = members.First(member => ReferenceEquals(member, anchorMember));
        if (members.Count == 1)
        {
            IReadOnlyList<IReadOnlyList<TepPoint2>> outerContours = Array.Empty<IReadOnlyList<TepPoint2>>();
            IReadOnlyList<TepPoint2>? footprint = plateAnchor.Footprint;
            if (footprint is not null && footprint.Count >= 3) outerContours = new[] { footprint };

            return new TepSlabPlate(
                floorNumber,
                members,
                plateAnchor,
                plateAnchor.AreaSquareMeters,
                0,
                outerContours,
                anchor.LevelName,
                plateAnchor.TopZMeters,
                outerContours.Count == 0 ? null : PolygonArea(plateAnchor.Footprint));
        }

        double area = members.Sum(member => member.AreaSquareMeters);
        return new TepSlabPlate(
            floorNumber,
            members,
            plateAnchor,
            area,
            union.PerimeterMeters,
            union.OuterContours,
            anchor.LevelName,
            plateAnchor.TopZMeters,
            union.AreaSquareMeters);
    }

    /// <summary>Тип элемента может быть плитой этажа: перекрытие; с ФП — ещё и фундаментная плита.</summary>
    private static bool IsPlateKind(TepElementKind kind, bool allowFoundationKind) =>
        kind == TepElementKind.Floor || (allowFoundationKind && kind == TepElementKind.FoundationSlab);

    /// <summary>
    ///     Плита перекрывает в плане одну из уже принятых плит этажа больше допустимого: это локальное
    ///     утолщение (или вторая плита поверх основной), а не соседняя — площадь считалась бы дважды.
    /// </summary>
    private static bool OverlapsAcceptedPlate(IReadOnlyList<TepPoint2> footprint, IReadOnlyList<TepSlabPlateMember> members)
    {
        foreach (TepSlabPlateMember member in members)
        {
            IReadOnlyList<TepPoint2>? memberFootprint = member.Footprint;
            if (memberFootprint is null || memberFootprint.Count < 3) continue;
            if (TepContourUnion.OverlapAreaSquareMeters(footprint, memberFootprint) > MaximumMergeOverlapSquareMeters)
                return true;
        }

        return false;
    }

    /// <summary>Площадь полигона (внешний контур), м² — по модулю, без вычитания отверстий.</summary>
    private static double PolygonArea(IReadOnlyList<TepPoint2>? polygon)
    {
        if (polygon is null || polygon.Count < 3) return 0;
        double sum = 0;
        for (var index = 0; index < polygon.Count; index++)
        {
            TepPoint2 current = polygon[index];
            TepPoint2 next = polygon[(index + 1) % polygon.Count];
            sum += current.X * next.Y - next.X * current.Y;
        }

        return Math.Abs(sum) / 2;
    }

    private static TepSlabPlateMember ToMember(TepElementRecord element) =>
        new(
            element.DocumentKey,
            element.ElementId,
            element.AreaSquareMeters ?? 0,
            element.Footprint,
            element.Corpus,
            element.MaxZMeters);

    /// <summary>
    ///     Элемент относится к этажу: параметр номера этажа (его пишет LevelParameter по фактической
    ///     геометрии) или имя уровня, на котором стоит плита. Оба признака равноправны: плита над
    ///     подземной частью стоит на уровне 1-го этажа, но параметр этажа у неё может быть «-1» (её верх
    ///     ниже 0,000) — для стены площади поверхности этажа плита нужна именно по уровню 1-го этажа.
    ///     Та же логика «параметр или имя уровня» — в проверке снимка (<c>TepModelValidator</c>).
    /// </summary>
    private static bool BelongsToFloor(TepElementRecord element, int floorNumber)
    {
        if (element.FloorNumber == floorNumber) return true;
        return FloorNumberParser.ParseLevelName(element.LevelName) == floorNumber;
    }
}
