using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.Cutoff.Core.Planning;
using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Cutoff.Models;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Визуализирует помещения 3D-формами: строит обобщённые модели объёмов помещений, пишет их в
///     рабочий набор «Обьемы_Помещений» и в служебные поля DirectShape — ApplicationId плагина и
///     UniqueId помещения, чтобы повторный запуск не создавал дубликаты. Свои объёмы определяются
///     по <see cref="RoomVolumeRules.IsOwnApplicationId" />; чужие free-form объёмы с «RoomId=»
///     в комментарии не трогаются.
/// </summary>
/// <remarks>
///     Операция выполняется на Revit-потоке и не должна вызываться из WPF-потока окна. Запись идёт
///     отдельной транзакцией на уровень: Undo даст несколько групп, зато большая модель не виснет на
///     одной транзакции. Прежний объём помещения удаляется только после успешного создания нового
///     (в той же транзакции): при сбое создания старый объём остаётся в модели. Документ не сохраняется.
/// </remarks>
public sealed class RoomVolumeService
{
    private const double MillimetresPerFoot = RoomHeightLimits.MillimetresPerFoot;

    private readonly WorksetService _worksets;

    /// <summary>Создаёт сервис объёмов помещений.</summary>
    public RoomVolumeService(WorksetService worksets)
    {
        _worksets = worksets ?? throw new ArgumentNullException(nameof(worksets));
    }

    /// <summary>Проверяет, какая геометрия получится для помещений, без записи в модель.</summary>
    public RoomVolumeAuditResult Audit(
        Document document,
        RoomVolumeOptions options,
        Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var selection = ReadRooms(document, options);
        var rooms = selection.Rooms;
        Report(progress, $"Помещений к проверке: {rooms.Count}. Чтение контуров…", 0, rooms.Count);
        var candidates = Analyze(document, rooms, progress);
        var rows = candidates.Select(candidate => ToAuditRow(document, candidate)).ToList();

        return new RoomVolumeAuditResult
        {
            Requested = rooms.Count,
            RoomsFound = candidates.Count,
            Ready = candidates.Count(item => item.Geometry is { Count: > 0 }),
            Failed = candidates.Count(item => item.Geometry is not { Count: > 0 }),
            ExcludedUnderground = selection.ExcludedUnderground,
            Rows = rows
        };
    }

    /// <summary>
    ///     Создаёт (или пересоздаёт) 3D-объёмы помещений отдельными транзакциями по уровням,
    ///     назначает рабочий набор и проверяет габариты созданных элементов после коммита.
    /// </summary>
    public RoomVolumeCreateResult Create(
        Document document,
        RoomVolumeOptions options,
        Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (document.IsReadOnly)
        {
            throw new InvalidOperationException(
                "Документ открыт только для чтения — создавать 3D-объёмы помещений нельзя.");
        }

        var selection = ReadRooms(document, options);
        var rooms = selection.Rooms;
        Report(progress, $"Помещений к обработке: {rooms.Count}. Чтение контуров…", 0, rooms.Count);
        var candidates = Analyze(document, rooms, progress);

        var ownShapes = CollectOwnShapes(document);
        var foreignRoomIds = CollectForeignRoomIds(document);
        var rows = new List<RoomVolumeRow>(candidates.Count);
        var toCreate = new List<PlannedVolume>();
        var skipped = new List<long>();
        var failed = new List<RoomVolumeFailure>();

        foreach (var candidate in candidates)
        {
            var room = candidate.Room;
            var roomId = ElementIdCompat.ToLong(room.Id);
            var row = new RoomVolumeRow
            {
                RoomId = roomId,
                Number = room.Number ?? string.Empty,
                Name = room.Name ?? string.Empty,
                LevelName = LevelNameOf(document, room),
                Method = candidate.Method ?? string.Empty,
                Solids = candidate.Geometry?.OfType<Solid>().Count() ?? 0,
                VolumeM3 = Math.Round(
                    RoomVolumeRules.ToCubicMeters(candidate.Geometry?.OfType<Solid>().Sum(solid => solid.Volume) ?? 0),
                    3)
            };
            rows.Add(row);

            if (candidate.Geometry is not { Count: > 0 })
            {
                row.Outcome = RoomVolumeOutcome.Failed;
                row.Error = candidate.Error ?? "Не удалось построить геометрию объёма.";
                failed.Add(new RoomVolumeFailure { RoomId = roomId, Error = row.Error });
                continue;
            }

            if (foreignRoomIds.Contains(roomId))
            {
                // Геометрия стороннего плагина не трогается: объём для помещения уже есть.
                row.Outcome = RoomVolumeOutcome.SkippedExisting;
                row.Error = "Объём помещения уже создан другим плагином (RoomId в комментарии).";
                skipped.Add(roomId);
                continue;
            }

            if (ownShapes.TryGetValue(room.UniqueId, out var existing))
            {
                if (!options.ReplaceExisting && existing.Any(HasVolumeGeometry))
                {
                    row.Outcome = RoomVolumeOutcome.SkippedExisting;
                    row.Error = "Объём плагина уже существует — пересоздание отключено в настройках.";
                    skipped.Add(roomId);
                    continue;
                }

                toCreate.Add(new PlannedVolume(candidate, row, existing));
                continue;
            }

            toCreate.Add(new PlannedVolume(candidate, row, Array.Empty<DirectShape>()));
        }

        if (toCreate.Count == 0)
        {
            // Ранний выход до EnsureWorkset: на пустой модели (или когда все объёмы уже есть)
            // включать режим совместной работы и создавать рабочий набор «на будущее» нельзя —
            // это необратимые изменения документа без единого созданного элемента.
            var warnings = ReadWarningsCount(document);
            return new RoomVolumeCreateResult
            {
                Requested = candidates.Count,
                ExcludedUnderground = selection.ExcludedUnderground,
                SkippedExisting = skipped,
                Failed = failed,
                WarningsBefore = warnings,
                WarningsAfter = warnings,
                Rows = rows,
                Notice = DescribeNothingToCreate(skipped.Count, failed.Count)
            };
        }

        var worksetMessages = new List<string>();
        var worksetId = EnsureWorkset(document, options, worksetMessages);
        var created = new List<PlannedVolume>();
        var warningsBefore = ReadWarningsCount(document);
        var processed = 0;

        foreach (var levelGroup in toCreate
                     .GroupBy(item => ElementIdCompat.ToLong(item.Candidate.Room.LevelId))
                     .OrderBy(group => BaseLevelElevation(group, document)))
        {
            var levelName = GroupLevelName(levelGroup);
            Report(progress, $"Создание 3D-объёмов: уровень «{levelName}»…", processed, toCreate.Count);
            processed += levelGroup.Count();

            var createdInLevel = new List<PlannedVolume>();
            using (var transaction = new Transaction(document, $"Отсечки: 3D-объёмы помещений — {levelName}"))
            {
                try
                {
                    transaction.Start();

                    // Сначала создаются новые объёмы: прежние остаются в модели, пока новый не
                    // создан и не получил геометрию (SetShape). При сбое создания старого объёма
                    // помещение не теряет.
                    foreach (var item in levelGroup)
                    {
                        if (CreateVolume(document, item, worksetId, worksetMessages))
                        {
                            createdInLevel.Add(item);
                            continue;
                        }

                        AddFailure(failed, item);
                    }

                    // Прежние объёмы удаляются только после успешного создания новых. Если удаление
                    // не удалось, исключение откатывает транзакцию уровня: старый объём остаётся,
                    // дубликата не появляется.
                    foreach (var item in createdInLevel) DeleteReplacedShapes(document, item);

                    Report(progress, "Фиксация изменений…", toCreate.Count, toCreate.Count);
                    var status = transaction.Commit();
                    if (status == TransactionStatus.Committed)
                    {
                        created.AddRange(createdInLevel);
                    }
                    else
                    {
                        foreach (var item in createdInLevel)
                        {
                            MarkFailed(item, created,
                                "Revit откатил транзакцию уровня — объём не пересоздан, прежний сохранён ("
                                + status + ").");
                            AddFailure(failed, item);
                        }
                    }
                }
                catch (Exception exception)
                {
                    TryRollback(transaction);
                    foreach (var item in createdInLevel)
                    {
                        MarkFailed(item, created,
                            "Не удалось пересоздать объём, прежний сохранён: " + exception.Message);
                        AddFailure(failed, item);
                    }
                }
            }
        }

        Report(progress, "Проверка созданных объёмов…", created.Count, created.Count);
        var validationFailures = Validate(document, created);

        return new RoomVolumeCreateResult
        {
            Requested = candidates.Count,
            ExcludedUnderground = selection.ExcludedUnderground,
            CreatedIds = created.Select(item => item.Row.DirectShapeId).Where(id => id > 0).ToList(),
            SkippedExisting = skipped,
            Failed = failed,
            ValidationFailures = validationFailures,
            WarningsBefore = warningsBefore,
            WarningsAfter = ReadWarningsCount(document),
            WorksetMessages = worksetMessages,
            Rows = rows
        };
    }

    private static string GroupLevelName(IGrouping<long, PlannedVolume> group)
        => group.First().Candidate.Room.Level?.Name ?? "без уровня";

    /// <summary>
    ///     Пояснение для прогона, где создавать нечего: все объёмы уже есть или геометрия ни для
    ///     одного помещения не построилась. Показывается в сводке, чтобы пустой прогон не был молчаливым.
    /// </summary>
    private static string DescribeNothingToCreate(int skipped, int failed)
    {
        if (failed == 0 && skipped > 0) return "создавать нечего: объёмы всех помещений уже есть.";
        if (skipped == 0 && failed > 0) return "создавать нечего: геометрия объёма не построена ни для одного помещения.";
        return "создавать нечего: новых объёмов нет.";
    }

    private static void MarkFailed(PlannedVolume item, ICollection<PlannedVolume> created, string message)
    {
        if (item.Row.Outcome == RoomVolumeOutcome.Failed) return;

        created.Remove(item);
        item.Row.Outcome = RoomVolumeOutcome.Failed;
        item.Row.DirectShapeId = 0;
        item.Row.Error = message;
    }

    private static void AddFailure(List<RoomVolumeFailure> failures, PlannedVolume item)
    {
        if (item.Row.Outcome != RoomVolumeOutcome.Failed) return;

        var roomId = item.Row.RoomId;
        if (failures.Any(failure => failure.RoomId == roomId)) return;
        failures.Add(new RoomVolumeFailure { RoomId = roomId, Error = item.Row.Error });
    }

    /// <summary>
    ///     Удаляет прежние объёмы помещения после успешного создания нового. Ошибка удаления
    ///     бросается: транзакция уровня откатится, и прежний объём останется в модели (лучше
    ///     сохранить старый объём, чем получить дубликат или потерять оба).
    /// </summary>
    private static void DeleteReplacedShapes(Document document, PlannedVolume item)
    {
        foreach (var shape in item.ReplacedShapes)
        {
            if (!shape.IsValidObject) continue;

            try
            {
                document.Delete(shape.Id);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    "не удалось удалить прежний объём: " + exception.Message,
                    exception);
            }
        }
    }

    private bool CreateVolume(
        Document document,
        PlannedVolume item,
        WorksetId worksetId,
        ICollection<string> worksetMessages)
    {
        var room = item.Candidate.Room;
        Element? shape = null;
        try
        {
            var categoryId = GetGenericModelCategoryId(document);
            if (categoryId is null)
            {
                item.Row.Outcome = RoomVolumeOutcome.Failed;
                item.Row.Error = "В документе нет категории «Обобщенные модели» — объём создать не из чего.";
                return false;
            }

            var directShape = DirectShape.CreateElement(document, categoryId);
            shape = directShape;
            directShape.ApplicationId = CutoffDefaults.RoomVolumeApplicationId;
            directShape.ApplicationDataId = room.UniqueId;

            var geometry = item.Candidate.Geometry!;
            if ((item.Candidate.Method ?? string.Empty).StartsWith("spatial_element_", StringComparison.Ordinal))
            {
                // Пространственная геометрия пишется поверхностным мешем: у такого элемента нет
                // солида, и downstream-код отсечек пересчитывает геометрию помещения сам.
                var surfaceMeshes = geometry.OfType<Solid>().SelectMany(solid => solid.Faces
                        .Cast<Face>()
                        .Select(face => face.Triangulate())
                        .Where(mesh => mesh is not null && mesh.NumTriangles > 0)
                        .Select(mesh => (GeometryObject)mesh))
                    .ToList();
                directShape.SetShape(surfaceMeshes);
            }
            else
            {
                directShape.SetShape(geometry);
            }

            TryWriteComment(directShape, room);
            if (!_worksets.TryAssign(directShape, worksetId) && worksetId != WorksetId.InvalidWorksetId)
            {
                worksetMessages.Add("Не удалось назначить рабочий набор объёмам помещений — "
                                    + "элементы остались в активном рабочем наборе.");
            }

            item.Row.Outcome = RoomVolumeOutcome.Created;
            item.Row.DirectShapeId = ElementIdCompat.ToLong(directShape.Id);
            item.Row.Error = string.Empty;
            return true;
        }
        catch (Exception exception)
        {
            if (shape is not null && shape.IsValidObject)
            {
                try
                {
                    document.Delete(shape.Id);
                }
                catch (Exception)
                {
                    // Заготовку удалить не удалось — транзакция уровня всё равно её откатит при ошибке.
                }
            }

            item.Row.Outcome = RoomVolumeOutcome.Failed;
            item.Row.DirectShapeId = 0;
            item.Row.Error = "Не удалось создать объём: " + exception.Message;
            return false;
        }
    }

    private static void TryWriteComment(DirectShape shape, Room room)
    {
        try
        {
            var comments = shape.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            if (comments is null || comments.IsReadOnly) return;
            comments.Set(RoomVolumeRules.BuildComment(room.Number ?? string.Empty, ElementIdCompat.ToLong(room.Id)));
        }
        catch (Exception)
        {
            // Комментарий — служебная пометка: без него объём всё равно опознаётся по ApplicationId
            // и ApplicationDataId, поэтому ошибка записи не прерывает создание.
        }
    }

    private static IReadOnlyList<RoomVolumeValidationFailure> Validate(
        Document document,
        IReadOnlyList<PlannedVolume> created)
    {
        var failures = new List<RoomVolumeValidationFailure>();
        foreach (var item in created)
        {
            var row = item.Row;
            if (!ElementIdCompat.TryCreate(row.DirectShapeId, out var shapeId) || shapeId is null) continue;

            try
            {
                var shape = document.GetElement(shapeId);
                var roomBox = item.Candidate.Room.get_BoundingBox(null);
                var shapeBox = shape?.get_BoundingBox(null);
                var geometry = shape?.get_Geometry(new Options());
                var solidCount = shape is null ? 0 : RoomVolumeGeometryFactory.Solids(geometry).Count();
                var meshCount = shape is null ? 0 : RoomVolumeGeometryFactory.Meshes(geometry).Count();
                var bottomDelta = shapeBox is null || roomBox is null
                    ? double.MaxValue
                    : Math.Abs(shapeBox.Min.Z - roomBox.Min.Z);
                var topDelta = shapeBox is null || roomBox is null
                    ? double.MaxValue
                    : Math.Abs(shapeBox.Max.Z - roomBox.Max.Z);

                if ((solidCount > 0 || meshCount > 0)
                    && bottomDelta <= RoomVolumeRules.ValidationToleranceMm / MillimetresPerFoot
                    && topDelta <= RoomVolumeRules.ValidationToleranceMm / MillimetresPerFoot)
                {
                    continue;
                }

                var failure = new RoomVolumeValidationFailure
                {
                    DirectShapeId = row.DirectShapeId,
                    RoomId = row.RoomId,
                    Solids = solidCount,
                    Meshes = meshCount,
                    BottomDeltaMm = RoundMillimetres(bottomDelta),
                    TopDeltaMm = RoundMillimetres(topDelta)
                };
                failures.Add(failure);

                row.Outcome = RoomVolumeOutcome.ValidationWarning;
                row.Error = "Габариты объёма не совпали с помещением: низ "
                            + Number(failure.BottomDeltaMm) + " мм, верх "
                            + Number(failure.TopDeltaMm) + " мм.";
            }
            catch (Exception exception)
            {
                row.Outcome = RoomVolumeOutcome.ValidationWarning;
                row.Error = "Не удалось проверить созданный объём: " + exception.Message;
            }
        }

        return failures;
    }

    private static List<RoomVolumeGeometryFactory.Candidate> Analyze(
        Document document,
        IReadOnlyList<Room> rooms,
        Action<string, int, int>? progress)
    {
        var candidates = new List<RoomVolumeGeometryFactory.Candidate>(rooms.Count);
        for (var index = 0; index < rooms.Count; index++)
        {
            Report(progress,
                $"Геометрия объёма: помещение {index + 1} из {rooms.Count}",
                index + 1,
                rooms.Count);
            candidates.Add(RoomVolumeGeometryFactory.AnalyzeOne(document, rooms[index]));
        }

        return candidates;
    }

    private static RoomVolumeRow ToAuditRow(Document document, RoomVolumeGeometryFactory.Candidate candidate)
    {
        var room = candidate.Room;
        var solids = candidate.Geometry?.OfType<Solid>().ToList() ?? new List<Solid>();
        return new RoomVolumeRow
        {
            RoomId = ElementIdCompat.ToLong(room.Id),
            Number = room.Number ?? string.Empty,
            Name = room.Name ?? string.Empty,
            LevelName = LevelNameOf(document, room),
            Method = candidate.Method ?? string.Empty,
            Solids = solids.Count,
            VolumeM3 = Math.Round(RoomVolumeRules.ToCubicMeters(solids.Sum(solid => solid.Volume)), 3),
            Outcome = candidate.Geometry is { Count: > 0 } ? RoomVolumeOutcome.Ready : RoomVolumeOutcome.Failed,
            Error = candidate.Error ?? string.Empty
        };
    }

    private static Dictionary<string, List<DirectShape>> CollectOwnShapes(Document document)
    {
        var result = new Dictionary<string, List<DirectShape>>(StringComparer.Ordinal);
        foreach (var shape in new FilteredElementCollector(document).OfClass(typeof(DirectShape)).Cast<DirectShape>())
        {
            string? applicationId;
            string? applicationDataId;
            try
            {
                applicationId = shape.ApplicationId;
                applicationDataId = shape.ApplicationDataId;
            }
            catch (Exception)
            {
                continue;
            }

            if (!IsOwnApplicationId(applicationId) || string.IsNullOrEmpty(applicationDataId)) continue;

            if (!result.TryGetValue(applicationDataId!, out var list))
            {
                list = new List<DirectShape>();
                result[applicationDataId!] = list;
            }

            list.Add(shape);
        }

        return result;
    }

    private static HashSet<long> CollectForeignRoomIds(Document document)
    {
        var roomIds = new HashSet<long>();
        foreach (var element in new FilteredElementCollector(document)
                     .OfCategory(BuiltInCategory.OST_GenericModel)
                     .WhereElementIsNotElementType())
        {
            if (element is DirectShape directShape)
            {
                string? applicationId;
                try
                {
                    applicationId = directShape.ApplicationId;
                }
                catch (Exception)
                {
                    continue;
                }

                if (IsOwnApplicationId(applicationId)) continue;
            }

            string? comment;
            try
            {
                comment = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString();
            }
            catch (Exception)
            {
                continue;
            }

            if (!RoomVolumeRules.TryParseRoomId(comment, out var roomId)) continue;
            if (!HasVolumeGeometry(element)) continue;
            roomIds.Add(roomId);
        }

        return roomIds;
    }

    private static bool HasVolumeGeometry(Element element)
    {
        try
        {
            var geometry = element.get_Geometry(new Options());
            return RoomVolumeGeometryFactory.Solids(geometry).Any()
                   || RoomVolumeGeometryFactory.Meshes(geometry).Any();
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool IsOwnApplicationId(string? applicationId)
        => RoomVolumeRules.IsOwnApplicationId(applicationId);

    private WorksetId EnsureWorkset(
        Document document,
        RoomVolumeOptions options,
        ICollection<string> messages)
    {
        if (string.IsNullOrWhiteSpace(options.WorksetName)) return WorksetId.InvalidWorksetId;

        try
        {
            return _worksets.EnsureWorkset(document, options.WorksetName, options.EnableWorksharingIfNeeded);
        }
        catch (Exception exception)
        {
            messages.Add("Рабочий набор «" + options.WorksetName.Trim() + "» не создан ("
                         + exception.Message + ") — объёмы останутся в активном рабочем наборе.");
            return WorksetId.InvalidWorksetId;
        }
    }

    private static (List<Room> Rooms, int ExcludedUnderground) ReadRooms(
        Document document,
        RoomVolumeOptions options)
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

        // Объём строится только для размещённых помещений: у непомещённого нет ни площади, ни
        // контура, и в отчёт оно попадало бы одной и той же ошибкой геометрии.
        var rooms = new List<Room>();
        var excludedUnderground = 0;
        foreach (var room in query)
        {
            if (room.Area <= RoomHeightLimits.RoomAreaEpsilon || room.Location is null) continue;

            // Фильтр «только надземные» по умолчанию выключен (как в источнике, где его у объёмов
            // вообще нет). Включённый фильтр считает пропущенные помещения для сводки.
            if (options.AboveGroundOnly && !RoomHeightLimits.IsAboveGround(BoundingBoxOf(room)?.Min.Z))
            {
                excludedUnderground++;
                continue;
            }

            rooms.Add(room);
        }

        return (rooms, excludedUnderground);
    }

    private static string LevelNameOf(Document document, Room room)
    {
        try
        {
            var levelId = room.LevelId;
            if (ElementIdCompat.ToLong(levelId) <= 0) return string.Empty;
            return (document.GetElement(levelId) as Level)?.Name ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static ElementId? GetGenericModelCategoryId(Document document)
    {
        try
        {
            return document.Settings.Categories.get_Item(BuiltInCategory.OST_GenericModel)?.Id;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static double BaseLevelElevation(IGrouping<long, PlannedVolume> group, Document document)
    {
        try
        {
            var level = document.GetElement(group.First().Candidate.Room.LevelId) as Level;
            return level?.Elevation ?? 0;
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

    private static double RoundMillimetres(double feet) => Math.Round(feet * MillimetresPerFoot, 1);

    private static string Number(double value) => value.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture);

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

    private sealed class PlannedVolume
    {
        public PlannedVolume(
            RoomVolumeGeometryFactory.Candidate candidate,
            RoomVolumeRow row,
            IReadOnlyList<DirectShape> replacedShapes)
        {
            Candidate = candidate;
            Row = row;
            ReplacedShapes = replacedShapes;
        }

        public RoomVolumeGeometryFactory.Candidate Candidate { get; }

        public RoomVolumeRow Row { get; }

        /// <summary>Прежние объёмы плагина для этого помещения, которые надо удалить перед созданием.</summary>
        public IReadOnlyList<DirectShape> ReplacedShapes { get; }
    }
}
