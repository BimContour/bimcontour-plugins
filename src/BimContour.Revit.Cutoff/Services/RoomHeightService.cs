using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.Cutoff.Core.Planning;
using BimContour.Revit.Cutoff.Models;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Поднимает высоту помещений до фактического низа ближайшего перекрытия: читает геометрию
///     перекрытий, сканирует помещение лучом вверх, подбирает верхний уровень и смещение и (в
///     <see cref="Apply" />) записывает их в параметры помещения. Алгоритм перенесён из
///     прежней редакции (<c>RoomHeightToSlab</c>) один-в-один: те же сэмплы, луч, правило
///     min/average, ConstraintShift и правило преобладающей отметки этажа.
/// </summary>
/// <remarks>
///     Операция выполняется на Revit-потоке и не должна вызываться из WPF-потока окна. Запись идёт
///     отдельной транзакцией на уровень (а не одной на всю модель): Undo даст несколько групп, зато
///     большая модель не виснет на одной гигантской транзакции. Помещения с read-only параметрами
///     верхнего ограничения не откатывают всю пачку — они попадают в результат как пропущенные.
///     Проверка после записи собирается в результат и никогда не бросает исключение после коммита.
/// </remarks>
public sealed class RoomHeightService
{
    private const double MillimetresPerFoot = RoomHeightLimits.MillimetresPerFoot;

    /// <summary>
    ///     Проверяет помещения без записи в модель: какие можно поднять, какие уже верные, какие
    ///     требуют ручной проверки.
    /// </summary>
    public RoomHeightAuditResult Audit(
        Document document,
        RoomHeightOptions options,
        Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var levels = ReadLevels(document);
        var selection = ReadRooms(document, options);
        var rooms = selection.Rooms;
        Report(progress, $"Помещений к проверке: {rooms.Count}. Чтение перекрытий…", 0, rooms.Count);
        var slabs = OverheadSlabIndex.Build(document);
        var items = Analyze(document, options, slabs, levels, rooms, progress);

        return new RoomHeightAuditResult
        {
            Rows = items.Select(ToRow).ToList(),
            RoomsTotal = items.Count,
            Placed = items.Count(item =>
                item.Room.Area > RoomHeightLimits.RoomAreaEpsilon && item.Room.Location is not null),
            ByStatus = items.GroupBy(item => item.Status)
                .ToDictionary(group => group.Key, group => group.Count()),
            ReadyCount = items.Count(item => item.Status == RoomHeightStatus.Ready),
            ExcludedUnderground = selection.ExcludedUnderground
        };
    }

    /// <summary>
    ///     Записывает верхний уровень и смещение помещений отдельными транзакциями по уровням и
    ///     сверяет результат повторным анализом. Расхождения, read-only параметры и откаты уровня
    ///     остаются строками отчёта: закоммиченное не теряется.
    /// </summary>
    public RoomHeightApplyResult Apply(
        Document document,
        RoomHeightOptions options,
        Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (document.IsReadOnly)
        {
            throw new InvalidOperationException(
                "Документ открыт только для чтения — записывать высоты помещений нельзя.");
        }

        var levels = ReadLevels(document);
        var selection = ReadRooms(document, options);
        var rooms = selection.Rooms;
        Report(progress, $"Помещений к проверке: {rooms.Count}. Чтение перекрытий…", 0, rooms.Count);
        var slabs = OverheadSlabIndex.Build(document);
        var items = Analyze(document, options, slabs, levels, rooms, progress);
        var ready = items.Where(item => item.Status == RoomHeightStatus.Ready).ToList();

        // Доступность параметров проверяется до транзакции: помещение с read-only верхним
        // ограничением (группа, design options, чужой рабочий набор) не должно откатывать пачку.
        var writable = new List<RoomItem>();
        foreach (var item in ready)
        {
            var upper = GetParameter(item.Room, BuiltInParameter.ROOM_UPPER_LEVEL);
            var offset = GetParameter(item.Room, BuiltInParameter.ROOM_UPPER_OFFSET);
            if (upper is null || offset is null)
            {
                item.Message = "У помещения нет параметра верхнего ограничения — запись пропущена.";
                continue;
            }

            if (upper.IsReadOnly || offset.IsReadOnly)
            {
                item.Message = "Параметры верхнего ограничения доступны только для чтения "
                               + "(группа, design options или рабочий набор) — запись пропущена.";
                continue;
            }

            writable.Add(item);
        }

        var warningsBefore = ReadWarningsCount(document);
        var writtenIds = new HashSet<long>();
        var processed = 0;

        foreach (var levelGroup in writable
                     .GroupBy(item => ElementIdCompat.ToLong(item.Room.LevelId))
                     .OrderBy(group => BaseLevelElevation(group, levels)))
        {
            var levelName = levelGroup.First().BaseLevel?.Name ?? "без уровня";
            Report(progress, $"Запись высот: уровень «{levelName}»…", processed, writable.Count);

            var levelWritten = new List<RoomItem>();
            using (var transaction = new Transaction(document, $"Отсечки: высоты помещений — {levelName}"))
            {
                try
                {
                    transaction.Start();
                    foreach (var item in levelGroup) WriteItem(item, levelWritten);
                    Report(progress, "Фиксация изменений…", writable.Count, writable.Count);

                    var status = transaction.Commit();
                    if (status == TransactionStatus.Committed)
                    {
                        foreach (var item in levelWritten)
                        {
                            item.Message = "Записано.";
                            writtenIds.Add(ElementIdCompat.ToLong(item.Room.Id));
                        }
                    }
                    else
                    {
                        foreach (var item in levelWritten)
                        {
                            item.Message = "Revit откатил транзакцию уровня — высота не записана ("
                                           + status + ").";
                        }
                    }
                }
                catch (Exception exception)
                {
                    TryRollback(transaction);
                    foreach (var item in levelGroup)
                    {
                        item.Message = "Не удалось записать высоты уровня: " + exception.Message;
                    }
                }
            }

            processed += levelGroup.Count();
        }

        // Проверка после коммита: пересчёт по тем же перекрытиям и уровням (они от записи высот не
        // меняются), поэтому индекс солидов и список уровней переиспользуются.
        Report(progress, "Проверка результата…", writable.Count, writable.Count);
        var verified = Analyze(document, options, slabs, levels, rooms, progress);
        var beforeById = new Dictionary<long, RoomItem>();
        foreach (var item in items) beforeById[ElementIdCompat.ToLong(item.Room.Id)] = item;

        var rows = new List<RoomHeightRow>(verified.Count);
        var manualReview = 0;
        foreach (var item in verified)
        {
            var row = ToRow(item);
            var roomId = row.RoomId;
            if (beforeById.TryGetValue(roomId, out var before) && !string.IsNullOrEmpty(before.Message))
            {
                row.Message = before.Message;
            }
            else if (writtenIds.Contains(roomId))
            {
                row.Message = "Записано.";
            }

            // Критерий проверки исходного алгоритма: всё, что не стало already_correct (кроме
            // no_overhead_floor и мёртвого variable_underside), считается провалом сверки.
            if (item.Room.Area > RoomHeightLimits.RoomAreaEpsilon
                && item.Status is not (RoomHeightStatus.AlreadyCorrect
                    or RoomHeightStatus.VariableUnderside
                    or RoomHeightStatus.NoOverheadFloor))
            {
                row.Message = Append(row.Message, "проверка после записи: верх не совпал с низом перекрытия");
            }

            if (item.Status is RoomHeightStatus.VariableUnderside or RoomHeightStatus.NoOverheadFloor)
            {
                manualReview++;
            }

            rows.Add(row);
        }

        Report(progress, "Готово.", verified.Count, verified.Count);

        return new RoomHeightApplyResult
        {
            Changed = writtenIds.Count,
            AlreadyCorrect = items.Count(item => item.Status == RoomHeightStatus.AlreadyCorrect),
            ExcludedUnplaced = items.Count(item => item.Status == RoomHeightStatus.Unplaced),
            ExcludedUnderground = selection.ExcludedUnderground,
            ManualReview = manualReview,
            WarningsBefore = warningsBefore,
            WarningsAfter = ReadWarningsCount(document),
            Rows = rows
        };
    }

    private static void WriteItem(RoomItem item, ICollection<RoomItem> levelWritten)
    {
        if (item.UpperLevel is null)
        {
            item.Message = "Не подобран верхний уровень — запись пропущена.";
            return;
        }

        try
        {
            var upper = GetParameter(item.Room, BuiltInParameter.ROOM_UPPER_LEVEL);
            var offset = GetParameter(item.Room, BuiltInParameter.ROOM_UPPER_OFFSET);
            if (upper is null || offset is null || upper.IsReadOnly || offset.IsReadOnly)
            {
                item.Message = "Параметр верхнего ограничения стал недоступен — запись пропущена.";
                return;
            }

            // Порядок записи как в источнике: сначала уровень (смена уровня может пересчитать
            // смещение), затем смещение.
            upper.Set(item.UpperLevel.Id);
            offset.Set(item.TargetOffset);
            levelWritten.Add(item);
        }
        catch (Exception exception)
        {
            item.Message = "Не удалось записать верхнее ограничение: " + exception.Message;
        }
    }

    private static List<RoomItem> Analyze(
        Document document,
        RoomHeightOptions options,
        OverheadSlabIndex slabs,
        IReadOnlyList<Level> levels,
        IReadOnlyList<Room> rooms,
        Action<string, int, int>? progress)
    {
        var tolerance = options.UndersideToleranceMm / MillimetresPerFoot;
        var levelElevations = levels.Select(level => level.Elevation).ToList();
        var items = new List<RoomItem>(rooms.Count);
        for (var index = 0; index < rooms.Count; index++)
        {
            Report(progress,
                $"Поиск низа перекрытия: помещение {index + 1} из {rooms.Count}",
                index + 1,
                rooms.Count);
            items.Add(AnalyzeRoom(document, rooms[index], levels, levelElevations, tolerance, slabs));
        }

        Report(progress, "Правило преобладающей отметки этажа…", rooms.Count, rooms.Count);
        ApplyPrevailingRule(items, document, levels, levelElevations, tolerance);
        return items;
    }

    private static RoomItem AnalyzeRoom(
        Document document,
        Room room,
        IReadOnlyList<Level> levels,
        IReadOnlyList<double> levelElevations,
        double tolerance,
        OverheadSlabIndex slabs)
    {
        var item = new RoomItem { Room = room, Status = RoomHeightStatus.Unplaced };
        item.BaseLevel = LevelOf(document, room.LevelId);
        if (room.Area <= RoomHeightLimits.RoomAreaEpsilon || room.Location is null)
        {
            item.Message = "Помещение не размещено (нет площади или точки размещения).";
            return item;
        }

        var baseLevel = item.BaseLevel;
        var baseOffset = GetParameterDouble(room, BuiltInParameter.ROOM_LOWER_OFFSET);
        var parameterBaseZ = (baseLevel?.Elevation ?? 0) + baseOffset;
        var roomBox = BoundingBoxOf(room);

        // Помещения внутри модельных групп перенесены по вертикали, а их параметры уровня остались
        // в системе координат группы. Геометрия — в проектных координатах, поэтому в параметры
        // пишется величина с обратным сдвигом.
        var baseZ = roomBox?.Min.Z ?? parameterBaseZ;
        item.ConstraintShift = baseZ - parameterBaseZ;

        var samples = RoomSamplingService.Samples(room);
        var hits = new List<OverheadSlabIndex.FoundUnderside>();
        foreach (var point in samples)
        {
            var found = slabs.FindUnderside(point, baseZ);
            if (found is not null) hits.Add(found.Value);
        }

        item.Samples = samples.Count;
        item.Hits = hits.Count;
        if (hits.Count == 0)
        {
            item.Status = RoomHeightStatus.NoOverheadFloor;
            item.Message = $"Перекрытие над помещением не найдено (лучи вверх из {samples.Count} точек).";
            return item;
        }

        var values = hits.Select(hit => hit.Z).ToList();
        item.HitGroups = RoomTopRules.BuildHitGroups(values);

        // Если разброс низов больше допуска, помещение останавливается на самом низком перекрытии,
        // чтобы объём никогда не проходил сквозь плиту; иначе берётся среднее.
        var target = RoomTopRules.ChooseTargetTop(values, tolerance) ?? values[0];
        var constraintTarget = target - item.ConstraintShift;

        var upperIndex = RoomTopRules.ChooseUpperLevelIndex(levelElevations, constraintTarget, tolerance);
        if (upperIndex < 0)
        {
            item.Status = RoomHeightStatus.NoUpperLevel;
            item.Message = "В документе нет уровней — верхнее ограничение записать некуда.";
            return item;
        }

        var upper = levels[upperIndex];
        var currentUpperId = GetParameterElementId(room, BuiltInParameter.ROOM_UPPER_LEVEL);
        var currentUpper = LevelOf(document, currentUpperId);
        var currentOffset = GetParameterDouble(room, BuiltInParameter.ROOM_UPPER_OFFSET);

        item.UpperLevel = upper;
        item.Floor = PickOverheadFloor(hits, target, tolerance);
        item.CurrentTop = (currentUpper?.Elevation ?? parameterBaseZ) + currentOffset + item.ConstraintShift;
        item.TargetTop = target;
        item.TargetOffset = constraintTarget - upper.Elevation;
        item.Status = RoomTopRules.IsAlreadyCorrect(
            item.CurrentTop,
            target,
            tolerance,
            ElementIdCompat.ToLong(currentUpperId),
            ElementIdCompat.ToLong(upper.Id))
            ? RoomHeightStatus.AlreadyCorrect
            : RoomHeightStatus.Ready;
        return item;
    }

    /// <summary>
    ///     Правило преобладающей отметки этажа: помещения в многоэтажных проёмах (лестницы, атриумы)
    ///     при вертикальном сэмплировании видят только кровлю. Если на этаже есть устойчивая отметка
    ///     низа перекрытия (не меньше трёх помещений в корзине 10 мм), ею ограничиваются выбросы
    ///     вверх — иначе объёмы помещений пересекались бы между этажами. Вверх правило не поднимает.
    /// </summary>
    private static void ApplyPrevailingRule(
        List<RoomItem> items,
        Document document,
        IReadOnlyList<Level> levels,
        IReadOnlyList<double> levelElevations,
        double tolerance)
    {
        var levelGroups = items
            .Where(item => item.TargetTop > 0
                           && item.Status is RoomHeightStatus.Ready or RoomHeightStatus.AlreadyCorrect)
            .GroupBy(item => ElementIdCompat.ToLong(item.Room.LevelId))
            .ToList();

        foreach (var levelGroup in levelGroups)
        {
            // Преобладающая отметка выбирается тем же чистым правилом Core, что проверяется
            // юнит-тестами (корзина 10 мм, порядок по количеству, не меньше трёх помещений).
            var prevailingTop = RoomTopRules.PrevailingTop(levelGroup.Select(item => item.TargetTop).ToList());
            if (prevailingTop is null) continue;

            var prevailingValue = prevailingTop.Value;
            var prevailingKey = RoomTopRules.GroupMillimetres(prevailingValue);
            var prevailing = levelGroup
                .Where(item => RoomTopRules.GroupMillimetres(item.TargetTop) == prevailingKey)
                .ToList();
            if (prevailing.Count == 0) prevailing = levelGroup.ToList();

            var prevailingFloor = prevailing
                .GroupBy(item => item.Floor is null ? -1 : ElementIdCompat.ToLong(item.Floor.Id))
                .OrderByDescending(group => group.Count())
                .First()
                .First()
                .Floor;

            foreach (var item in levelGroup.Where(item =>
                         RoomTopRules.ShouldAdjustUpward(item.TargetTop, prevailingValue, tolerance)))
            {
                var constraintTarget = prevailingValue - item.ConstraintShift;
                var upperIndex = RoomTopRules.ChooseUpperLevelIndex(levelElevations, constraintTarget, tolerance);
                if (upperIndex < 0) continue;

                var upper = levels[upperIndex];
                var currentUpperId = GetParameterElementId(item.Room, BuiltInParameter.ROOM_UPPER_LEVEL);

                item.TargetTop = prevailingValue;
                item.UpperLevel = upper;
                item.Floor = prevailingFloor;
                item.TargetOffset = constraintTarget - upper.Elevation;
                item.Status = RoomTopRules.IsAlreadyCorrect(
                    item.CurrentTop,
                    prevailingValue,
                    tolerance,
                    ElementIdCompat.ToLong(currentUpperId),
                    ElementIdCompat.ToLong(upper.Id))
                    ? RoomHeightStatus.AlreadyCorrect
                    : RoomHeightStatus.Ready;
                item.HitGroups += "; adjusted_to_storey_plane";
            }

            // Помещение в сквозном проёме может вообще не иметь прямого попадания: если у этажа есть
            // надёжная преобладающая отметка, помещение ограничивается ею, а не уходит под кровлю.
            foreach (var item in items.Where(candidate =>
                         ElementIdCompat.ToLong(candidate.Room.LevelId) == levelGroup.Key
                         && candidate.Status == RoomHeightStatus.NoOverheadFloor))
            {
                var constraintTarget = prevailingValue - item.ConstraintShift;
                var upperIndex = RoomTopRules.ChooseUpperLevelIndex(levelElevations, constraintTarget, tolerance);
                if (upperIndex < 0) continue;

                var upper = levels[upperIndex];
                var currentUpperId = GetParameterElementId(item.Room, BuiltInParameter.ROOM_UPPER_LEVEL);
                var currentUpper = LevelOf(document, currentUpperId);
                var baseOffset = GetParameterDouble(item.Room, BuiltInParameter.ROOM_LOWER_OFFSET);
                var currentOffset = GetParameterDouble(item.Room, BuiltInParameter.ROOM_UPPER_OFFSET);
                var parameterBaseZ = (item.BaseLevel?.Elevation ?? 0) + baseOffset;

                item.CurrentTop = (currentUpper?.Elevation ?? parameterBaseZ)
                                  + currentOffset + item.ConstraintShift;
                item.TargetTop = prevailingValue;
                item.UpperLevel = upper;
                item.Floor = prevailingFloor;
                item.TargetOffset = constraintTarget - upper.Elevation;
                item.Status = RoomTopRules.IsAlreadyCorrect(
                    item.CurrentTop,
                    prevailingValue,
                    tolerance,
                    ElementIdCompat.ToLong(currentUpperId),
                    ElementIdCompat.ToLong(upper.Id))
                    ? RoomHeightStatus.AlreadyCorrect
                    : RoomHeightStatus.Ready;
                item.HitGroups = "adjusted_to_storey_plane_no_direct_hit";
            }
        }
    }

    private static List<Level> ReadLevels(Document document)
        => new FilteredElementCollector(document)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(level => level.Elevation)
            .ToList();

    private static (List<Room> Rooms, int ExcludedUnderground) ReadRooms(
        Document document,
        RoomHeightOptions options)
    {
        IEnumerable<Room> query = new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>();

        if (options.LevelIds.Count > 0)
        {
            var levelIds = new HashSet<long>(options.LevelIds);
            query = query.Where(room => levelIds.Contains(ElementIdCompat.ToLong(room.LevelId)));
        }

        var rooms = new List<Room>();
        var excludedUnderground = 0;
        foreach (var room in query)
        {
            // Фильтр «только надземные» по умолчанию выключен (как в источнике). Включённый фильтр
            // считает пропущенные помещения, чтобы сводка не молчала о подземных этажах.
            if (options.AboveGroundOnly && !RoomHeightLimits.IsAboveGround(BoundingBoxOf(room)?.Min.Z))
            {
                excludedUnderground++;
                continue;
            }

            rooms.Add(room);
        }

        return (rooms, excludedUnderground);
    }

    private static Floor? PickOverheadFloor(
        IReadOnlyList<OverheadSlabIndex.FoundUnderside> hits,
        double target,
        double tolerance)
    {
        var withinTolerance = hits.Where(hit => Math.Abs(hit.Z - target) <= tolerance).ToList();
        if (withinTolerance.Count == 0) withinTolerance = hits.ToList();

        return withinTolerance
            .GroupBy(hit => ElementIdCompat.ToLong(hit.Floor.Id))
            .OrderByDescending(group => group.Count())
            .First()
            .First()
            .Floor;
    }

    private static double BaseLevelElevation(IGrouping<long, RoomItem> levelGroup, IReadOnlyList<Level> levels)
    {
        var levelId = levelGroup.Key;
        foreach (var level in levels)
        {
            if (ElementIdCompat.ToLong(level.Id) == levelId) return level.Elevation;
        }

        return 0;
    }

    private static RoomHeightRow ToRow(RoomItem item)
    {
        var row = new RoomHeightRow
        {
            RoomId = ElementIdCompat.ToLong(item.Room.Id),
            Number = item.Room.Number ?? string.Empty,
            Name = item.Room.Name ?? string.Empty,
            LevelName = item.BaseLevel?.Name ?? string.Empty,
            Status = item.Status,
            Samples = item.Samples,
            Hits = item.Hits,
            HitGroups = item.HitGroups,
            OverheadFloorId = item.Floor is null ? 0 : ElementIdCompat.ToLong(item.Floor.Id),
            UpperLevelId = item.UpperLevel is null ? 0 : ElementIdCompat.ToLong(item.UpperLevel.Id),
            UpperLevelName = item.UpperLevel?.Name ?? string.Empty,
            CurrentTopMm = ToMillimetres(item.CurrentTop),
            TargetUndersideMm = ToMillimetres(item.TargetTop),
            TargetOffsetMm = ToMillimetres(item.TargetOffset),
            ConstraintShiftMm = ToMillimetres(item.ConstraintShift)
        };
        row.Message = string.IsNullOrEmpty(item.Message) ? Describe(item) : item.Message;
        return row;
    }

    private static string Describe(RoomItem item)
    {
        switch (item.Status)
        {
            case RoomHeightStatus.Unplaced:
                return "Помещение не размещено — пропущено.";
            case RoomHeightStatus.NoOverheadFloor:
                return "Перекрытие над помещением не найдено — ручная проверка.";
            case RoomHeightStatus.NoUpperLevel:
                return "Не найден подходящий верхний уровень.";
            case RoomHeightStatus.Ready:
                return $"Будет поднято до уровня «{item.UpperLevel?.Name ?? "?"}», смещение "
                       + Number(item.TargetOffset) + " мм; низ перекрытия "
                       + Number(item.TargetTop) + " мм; попаданий " + item.Hits + " из " + item.Samples + ".";
            case RoomHeightStatus.AlreadyCorrect:
                return $"Верх уже совпадает с низом перекрытия ({Number(item.TargetTop)} мм) — "
                       + $"уровень «{item.UpperLevel?.Name ?? "?"}»; попаданий {item.Hits} из {item.Samples}.";
            case RoomHeightStatus.VariableUnderside:
                return "Переменный низ перекрытия — ручная проверка.";
            default:
                return string.Empty;
        }
    }

    private static string Append(string message, string note)
        => string.IsNullOrEmpty(message) ? note : message + "; " + note;

    private static double ToMillimetres(double feet) => Math.Round(feet * MillimetresPerFoot, 1);

    private static string Number(double feet)
        => ToMillimetres(feet).ToString("0.#", CultureInfo.CurrentCulture);

    private static int ReadWarningsCount(Document document)
    {
        try
        {
            return document.GetWarnings().Count;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static BoundingBoxXYZ? BoundingBoxOf(Element element)
    {
        try
        {
            return element.get_BoundingBox(null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Parameter? GetParameter(Element element, BuiltInParameter parameter)
    {
        try
        {
            return element.get_Parameter(parameter);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static double GetParameterDouble(Element element, BuiltInParameter parameter)
    {
        try
        {
            return element.get_Parameter(parameter)?.AsDouble() ?? 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static ElementId? GetParameterElementId(Element element, BuiltInParameter parameter)
    {
        try
        {
            return element.get_Parameter(parameter)?.AsElementId();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Level? LevelOf(Document document, ElementId? elementId)
    {
        if (elementId is null || ElementIdCompat.ToLong(elementId) <= 0) return null;

        try
        {
            return document.GetElement(elementId) as Level;
        }
        catch (Exception)
        {
            // Id уровня не разрешается (R22/R23 и id выше int32.MaxValue) — уровень не найден.
            return null;
        }
    }

    private static void TryRollback(Transaction transaction)
    {
        try
        {
            if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
        }
        catch (Exception)
        {
            // Транзакция уже закрыта — исходная ошибка важнее.
        }
    }

    private static void Report(Action<string, int, int>? progress, string message, int processed, int total)
        => progress?.Invoke(message, processed, total);

    private sealed class RoomItem
    {
        public Room Room = null!;
        public Level? BaseLevel;
        public Level? UpperLevel;
        public Floor? Floor;
        public double CurrentTop;
        public double TargetTop;
        public double TargetOffset;
        public double ConstraintShift;
        public int Samples;
        public int Hits;
        public string HitGroups = string.Empty;
        public RoomHeightStatus Status;
        public string Message = string.Empty;
    }
}
