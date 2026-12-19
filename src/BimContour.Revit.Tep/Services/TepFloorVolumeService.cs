using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Проверочные элементы-объёмы по плитам КР этажей: для каждого этажа по внешнему контуру плиты
///     перекрытия КР строится прямой элемент-объём (выдавливание контура на высоту этажа — расстояние
///     между уровнем этажа и следующим). Площадь плиты × высота = объём этажа; позиции 13/14
///     «Строительный объём НЧ/ПЧ» суммируют эти объёмы, а кнопка «Показать контур в модели» выделяет
///     построенные элементы.
/// </summary>
/// <remarks>
///     Работает на Revit-потоке, в собственной транзакции. Элементы-объёмы создаются как
///     <see cref="DirectShape" /> в категории «Обобщенные модели» на проверочном типе позиции:
///     «ТЭП 777.13» у надземных этажей, «ТЭП 777.14» у подземных (код по классификатору записан
///     в параметр типа), помечаются в «Комментариях» и в «Марке» (код позиции, номер этажа и id плиты),
///     поэтому повторный расчёт переиспользует их, а кнопка удаления убирает только созданные плагином.
///     На каждый элемент пишется объём этажа — в «Demo_Длина элемента» числом и в «Demo_Примечание»
///     с единицей (<see cref="TepCheckElementWriter" />). Плита этажа выбирается через
///     <see cref="TepSlabPlateSelector" />: для объединённой плиты строится по одному элементу-объёму
///     на каждую вошедшую в неё плиту, а измерение суммирует их площадь. Для плит из связей живая
///     геометрия недоступна — объём строится по контуру в плане из снимка (примечание в измерении).
///     Уровень активного документа выбирает <see cref="TepActiveLevelResolver" />: при отсутствии уровня
///     этажа проверочный объём ставится на ближайший по отметке уровень, а контуры петель строятся на
///     отметке плиты (уровень плюс смещение), чтобы выдавливание начиналось от верха плиты.
/// </remarks>
public sealed class TepFloorVolumeService
{
    /// <summary>Значение параметра «Комментарии» у созданных плагином проверочных объёмов.</summary>
    public const string CommentsMarker = "ТЭП: объём этажа (можно удалить)";

    // «Марка» проверочного объёма: код позиции и ключ «этаж:id плиты». Версия v3 добавила код позиции
    // (в модели видно, чей это элемент); марки прежних версий v2 разбираются и переиспользуются —
    // элементы прошлых прогонов переводятся на новый тип и получают новую марку.
    private const string MarkPrefix = "ТЭП-объём v3: ";
    private const string LegacyMarkPrefix = "ТЭП-объём v2: ";
    private const double MetersPerFoot = 0.3048;
    private const double FeetPerMeter = 1.0 / MetersPerFoot;
    private const double PointToleranceFeet = 0.001 * FeetPerMeter;

    /// <summary>
    ///     Минимальная правдоподобная высота этажа, м: меньше — плита этажа выбрана неверно (например,
    ///     плита нижнего подземного этажа лежит на одном верху с плитой вышележащего), высота берётся
    ///     по отметкам уровней, а объём не считается по такой высоте.
    /// </summary>
    private const double MinimumPlausibleFloorHeightMeters = 0.2;

    /// <summary>
    ///     Строит (или переиспользует) проверочные элементы-объёмы для всех этажей, у которых есть
    ///     плита КР, и возвращает объёмы по этажам.
    /// </summary>
    /// <param name="document">Активный документ, в котором строятся элементы-объёмы.</param>
    /// <param name="snapshot">Снимок модели: из него выбираются плиты КР по уровням и высоты этажей.</param>
    /// <param name="settings">Настройки расчёта: код перекрытия КР и имя параметра этажа.</param>
    /// <returns>Объёмы по этажам, пояснения или ошибка.</returns>
    public TepFloorVolumeResult BuildAll(Document document, TepModelSnapshot snapshot, TepSettings settings)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var messages = new List<string>();
        if (document.IsReadOnly)
        {
            return new TepFloorVolumeResult(
                messages, "Активный документ открыт только для чтения — построить проверочные объёмы нельзя.");
        }

        TepCheckElementCode aboveCode = TepCheckElementCatalog.Required("volume-above-ground");
        TepCheckElementCode undergroundCode = TepCheckElementCatalog.Required("volume-underground");

        ElementId? categoryId = GetGenericModelCategoryId(document);
        if (categoryId is null)
        {
            return new TepFloorVolumeResult(
                messages, "В документе нет категории «Обобщенные модели» — проверочные объёмы не из чего создать.");
        }

        TepFloorMap floors = TepFloorMap.Build(snapshot, settings);
        List<VolumeTarget> targets = SelectTargets(snapshot, settings, floors, messages);
        if (targets.Count == 0)
        {
            return new TepFloorVolumeResult(
                messages, "В модели не найдены плиты КР (код «" + settings.FloorSlabTypeCode
                + "») на уровнях этажей с известной высотой — объёмы строить не из чего.");
        }

        List<DirectShape> existing = FindVolumeShapes(document);
        var existingByKey = new Dictionary<string, List<DirectShape>>(StringComparer.Ordinal);
        var orphanShapes = new List<DirectShape>();
        foreach (DirectShape shape in existing)
        {
            if (TryParseShapeMark(ReadShapeMark(shape), out string? key))
            {
                if (!existingByKey.TryGetValue(key!, out List<DirectShape>? list))
                {
                    list = new List<DirectShape>();
                    existingByKey[key!] = list;
                }

                list.Add(shape);
            }
            else
            {
                orphanShapes.Add(shape);
            }
        }

        var measures = new List<TepFloorVolumeMeasure>(targets.Count);
        var toCreate = new List<VolumeCreation>();
        var reusedShapes = new List<DirectShape>();
        var reusedShapeTargets = new List<(DirectShape Shape, VolumeTarget Target, string Key)>();
        var reusedFloors = 0;
        var mergedPlates = 0;

        // Уровень активного документа для проверочных объёмов: точное совпадение номера этажа/имени
        // уровня, а если такого уровня нет — ближайший по отметке верха плиты уровень со смещением
        // объёма (плита ПЧ из связи при надземной модели АР). Уровни читаются один раз на весь Build.
        var levelResolver = new TepActiveLevelResolver(document, settings);
        foreach (VolumeTarget target in targets)
        {
            TepActiveLevelPlacement? placement = levelResolver.Resolve(target.FloorNumber, target.Plate.LevelName, target.Plate.TopZMeters);
            if (placement is null)
            {
                messages.Add("Этаж " + FloorNumberParser.Format(target.FloorNumber)
                             + ": в активном документе нет уровня с этим номером — объём не построен.");
                continue;
            }

            if (placement.IsApproximate) messages.Add(ApproximateMessage(target.FloorNumber, placement));

            var reusedShapeIds = new List<long>();
            var missingMembers = new List<TepSlabPlateMember>();
            foreach (TepSlabPlateMember member in target.Plate.Members)
            {
                string key = BuildShapeKey(target.FloorNumber, member.ElementId);
                if (existingByKey.TryGetValue(key, out List<DirectShape>? reused) && reused.Count > 0)
                {
                    existingByKey.Remove(key);
                    reusedShapeIds.AddRange(reused.Select(shape => shape.Id.ToLong()));
                    reusedShapes.AddRange(reused);
                    foreach (DirectShape shape in reused) reusedShapeTargets.Add((shape, target, key));
                }
                else
                {
                    missingMembers.Add(member);
                }
            }

            if (missingMembers.Count == 0)
            {
                measures.Add(CreateMeasure(target, reusedShapeIds, source: null, note: null));
                reusedFloors++;
                if (target.Plate.IsMerged) mergedPlates++;
                continue;
            }

            toCreate.Add(new VolumeCreation(
                target, placement.Level, placement.OffsetMeters * FeetPerMeter, missingMembers, reusedShapeIds));
        }

        List<DirectShape> staleShapes = orphanShapes;
        foreach (List<DirectShape> shapes in existingByKey.Values) staleShapes.AddRange(shapes);

        // Рабочий набор «ТЭП»: проверочные объёмы прошлых прогонов тоже переносим в него,
        // поэтому транзакция нужна и тогда, когда создавать/удалять нечего.
        WorksetId? existingWorkset = TepWorksetScope.FindExisting(document);
        bool worksetFix = document.IsWorkshared
                          && (existingWorkset is null
                              || reusedShapes.Any(shape => TepWorksetScope.NeedsFix(shape, existingWorkset)));

        // Проверочные объёмы — на типе позиции: «ТЭП 777.13» у надземных этажей, «ТЭП 777.14»
        // у подземных. Переиспользуемые объёмы прошлых прогонов тоже переводятся на него.
        DirectShapeType? existingAboveType = TepDemoTypes.FindVolumeType(document, aboveCode.TypeName);
        DirectShapeType? existingUndergroundType = TepDemoTypes.FindVolumeType(document, undergroundCode.TypeName);
        bool typeFix = reusedShapeTargets.Any(item =>
            HasOtherType(item.Shape, item.Target, existingAboveType, existingUndergroundType));

        // «Demo_Примечание» и служебные параметры переиспользуемых объёмов обновляются, только если
        // значение отличается.
        bool notesFix = reusedShapeTargets.Any(item => TepCheckElementNote.NeedsUpdate(
            item.Shape, FloorVolumeCubicMeters(item.Target), TepUnit.CubicMeter));

        if (toCreate.Count > 0 || staleShapes.Count > 0 || worksetFix || typeFix || notesFix)
        {
            using var transaction = new Transaction(document, "ТЭП: проверочные объёмы этажей");
            try
            {
                transaction.Start();

                // Предупреждения Revit удаляются до failure-обработки: иначе при подавленных диалогах
                // и внешнем failure-скоупе расчёта предупреждение откатывает транзакцию (Commit
                // возвращает RolledBack без исключения), и проверочных объёмов в модели не остаётся.
                FailureHandlingOptions failureOptions = transaction.GetFailureHandlingOptions();
                failureOptions.SetFailuresPreprocessor(new TepWarningSuppressor());
                failureOptions.SetClearAfterRollback(true);
                transaction.SetFailureHandlingOptions(failureOptions);

                TepWorksetScope workset = TepWorksetScope.Enter(document, messages);
                foreach (DirectShape shape in reusedShapes) workset.Apply(shape);

                // Служебные параметры проверочных объёмов: Demo_Описание, Demo_Длина элемента (объём этажа),
                // корпус/этаж/подземная часть; «Марка» получает код позиции. Причины сбоя записи —
                // в сообщениях прогона.
                var writer = new TepCheckElementWriter(settings, messages);
                string? corpus = snapshot.DefaultCorpus;
                foreach ((DirectShape shape, VolumeTarget target, string key) in reusedShapeTargets)
                {
                    TepCheckElementCode reusedCode = CodeOf(target, aboveCode, undergroundCode);
                    writer.Apply(shape, reusedCode, FloorVolumeCubicMeters(target), TepUnit.CubicMeter, corpus,
                        target.FloorNumber, target.FloorNumber < 0);
                    ApplyShapeMark(shape, reusedCode, key);
                }

                int removed = DeleteShapes(document, staleShapes);
                if (removed > 0) messages.Add("Предыдущие проверочные объёмы заменены (удалено: " + removed + ").");

                DirectShapeType? volumeType = TepDemoTypes.GetOrCreateVolumeType(document, categoryId, settings, aboveCode, messages);
                DirectShapeType? undergroundVolumeType = TepDemoTypes.GetOrCreateVolumeType(document, categoryId, settings, undergroundCode, messages);
                int retyped = RetypeShapes(reusedShapeTargets, volumeType, undergroundVolumeType);
                if (retyped > 0)
                {
                    messages.Add("Проверочные объёмы переведены на типы «" + aboveCode.TypeName + "»/«"
                                 + undergroundCode.TypeName + "»: " + retyped + ".");
                    TepDemoTypes.DeleteUnusedTypes(document, messages);
                }

                var createdFloors = 0;
                foreach (VolumeCreation creation in toCreate)
                {
                    VolumeTarget target = creation.Target;
                    List<long> createdElementIds = new(creation.ReusedShapeIds);
                    var sources = new List<string>();
                    var notes = new List<string>();
                    var failedMembers = 0;
                    foreach (TepSlabPlateMember member in creation.MissingMembers)
                    {
                        List<CurveLoop> loops = ResolveLoops(
                            document, snapshot, member, creation.Level, creation.OffsetFeet, out string source, out string? note);
                        if (!sources.Contains(source, StringComparer.Ordinal)) sources.Add(source);
                        if (!string.IsNullOrWhiteSpace(note) && !notes.Contains(note!, StringComparer.Ordinal)) notes.Add(note!);
                        if (loops.Count == 0)
                        {
                            messages.Add("Этаж " + FloorNumberParser.Format(target.FloorNumber)
                                         + ": не удалось прочитать контур плиты КР — объём не построен.");
                            failedMembers++;
                            continue;
                        }

                        try
                        {
                            double heightFeet = target.HeightMeters * FeetPerMeter;
                            Solid? solid = CreateVolumeSolid(loops, heightFeet, out string? solidNote);
                            if (solid is null)
                            {
                                messages.Add("Этаж " + FloorNumberParser.Format(target.FloorNumber)
                                             + ": не удалось выдавить контур плиты КР — объём не построен.");
                                failedMembers++;
                                continue;
                            }

                            TepCheckElementCode createdCode = CodeOf(target, aboveCode, undergroundCode);
                            DirectShapeType? type = target.FloorNumber < 0 ? undergroundVolumeType : volumeType;
                            DirectShape shape = DirectShape.CreateElement(document, categoryId);
                            if (type is not null) shape.SetTypeId(type.Id);
                            shape.SetShape(new GeometryObject[] { solid });
                            writer.Apply(shape, createdCode, FloorVolumeCubicMeters(target), TepUnit.CubicMeter, corpus,
                                target.FloorNumber, target.FloorNumber < 0);
                            shape.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.Set(CommentsMarker);
                            ApplyShapeMark(shape, createdCode, BuildShapeKey(target.FloorNumber, member.ElementId));
                            workset.Apply(shape);
                            createdElementIds.Add(shape.Id.ToLong());
                            if (!string.IsNullOrWhiteSpace(solidNote) && !notes.Contains(solidNote!, StringComparer.Ordinal))
                                notes.Add(solidNote!);
                        }
                        catch (Exception exception)
                        {
                            messages.Add("Этаж " + FloorNumberParser.Format(target.FloorNumber)
                                         + ": не удалось построить проверочный объём («" + exception.Message + "»).");
                            failedMembers++;
                        }
                    }

                    if (createdElementIds.Count == 0)
                    {
                        // Проверочную геометрию построить не удалось, но площадь плиты и высота этажа
                        // измерены: объём этажа (площадь × высота) известен и должен войти в позиции
                        // 4/5, 13/14. Строка помечается примечанием, а почему не построен объём —
                        // в предупреждениях прогона.
                        notes.Add("проверочный объём не построен");
                        string? failedNote = notes.Count == 0 ? null : string.Join("; ", notes);
                        string? failedSource = sources.Count == 0 ? null : string.Join(", ", sources);
                        measures.Add(CreateMeasure(target, Array.Empty<long>(), failedSource, failedNote));
                        continue;
                    }

                    if (failedMembers > 0)
                        notes.Add("часть плит объединённой плиты не построена (" + failedMembers + " шт.)");
                    string? sourceText = sources.Count == 0 ? null : string.Join(", ", sources);
                    string? noteText = notes.Count == 0 ? null : string.Join("; ", notes);
                    measures.Add(CreateMeasure(target, createdElementIds, sourceText, noteText));
                    createdFloors++;
                    if (target.Plate.IsMerged) mergedPlates++;
                }

                TransactionStatus status = transaction.Commit();
                if (status != TransactionStatus.Committed)
                {
                    return new TepFloorVolumeResult(
                        messages,
                        "Проверочные объёмы этажей не построены: Revit откатил транзакцию ("
                        + status + ").");
                }

                if (toCreate.Count > 0)
                {
                    messages.Add("Построены проверочные объёмы этажей: " + createdFloors
                                 + (reusedFloors > 0 ? ", переиспользовано: " + reusedFloors : "")
                                 + (mergedPlates > 0 ? ", объединённых плит: " + mergedPlates : "") + ".");
                }
                else if (worksetFix)
                {
                    messages.Add("Проверочные объёмы этажей перенесены в рабочий набор «"
                                 + TepConstants.CheckWorksetName + "»: этажей " + reusedFloors + ".");
                }
            }
            catch (Exception exception)
            {
                try
                {
                    if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
                }
                catch (Exception)
                {
                    // Транзакция уже отменена/закрыта — исходная ошибка важнее.
                }

                return new TepFloorVolumeResult(messages, "Не удалось построить проверочные объёмы: " + exception.Message);
            }
        }
        else if (reusedFloors > 0)
        {
            messages.Add("Проверочные объёмы этажей уже построены плагином: " + reusedFloors + ".");
        }

        measures.Sort((first, second) => first.FloorNumber.CompareTo(second.FloorNumber));
        if (measures.Count == 0)
        {
            return new TepFloorVolumeResult(messages, "Ни по одному этажу не удалось построить проверочный объём.");
        }

        return new TepFloorVolumeResult(measures, messages);
    }

    /// <summary>Удаляет построенные плагином проверочные объёмы из активного документа.</summary>
    /// <param name="document">Активный документ.</param>
    /// <returns>Пояснение, сколько элементов удалено, или ошибка.</returns>
    public TepFloorVolumeResult RemoveAll(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (document.IsReadOnly)
        {
            return new TepFloorVolumeResult(error: "Активный документ открыт только для чтения — удалять нечего.");
        }

        List<DirectShape> shapes = FindVolumeShapes(document);
        if (shapes.Count == 0)
        {
            return new TepFloorVolumeResult(messages: new[] { "Проверочных объёмов в документе нет." });
        }

        using var transaction = new Transaction(document, "ТЭП: удаление проверочных объёмов");
        try
        {
            transaction.Start();

            // Удаление проверочных объёмов идёт через failure-препроцессор: у элементов плагина бывают
            // объединения с элементами модели, и ошибки их сохранения иначе откатывают транзакцию.
            FailureHandlingOptions failureOptions = transaction.GetFailureHandlingOptions();
            failureOptions.SetFailuresPreprocessor(new TepWarningSuppressor());
            failureOptions.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(failureOptions);

            int removed = DeleteShapes(document, shapes);
            var messages = new List<string> { "Удалено проверочных объёмов: " + removed + "." };
            TepDemoTypes.DeleteUnusedTypes(document, messages);
            TransactionStatus status = transaction.Commit();
            if (status != TransactionStatus.Committed)
            {
                return new TepFloorVolumeResult(
                    error: "Не удалось удалить проверочные объёмы: Revit откатил транзакцию (" + status + ").");
            }

            return new TepFloorVolumeResult(messages: messages);
        }
        catch (Exception exception)
        {
            try
            {
                if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
            }
            catch (Exception)
            {
                // см. выше
            }

            return new TepFloorVolumeResult(error: "Не удалось удалить проверочные объёмы: " + exception.Message);
        }
    }

    /// <summary>
    ///     Цели: по каждому уровню (включая подземные) — плита КР этажа и высота этажа (расстояние до
    ///     следующего уровня; для -1 следующий — 1-й этаж; у верхнего этажа — ближайший уровень выше,
    ///     то есть кровля).
    /// </summary>
    private static List<VolumeTarget> SelectTargets(
        TepModelSnapshot snapshot,
        TepSettings settings,
        TepFloorMap floors,
        List<string> messages)
    {
        var targets = new List<VolumeTarget>();
        var floorNumbers = new SortedSet<int>();
        foreach (TepLevelInfo level in snapshot.Levels)
        {
            int? number = level.FloorNumber ?? FloorNumberParser.ParseLevelName(level.Name);
            if (number is not null && number.Value != 0) floorNumbers.Add(number.Value);
        }

        // Этажи берутся ещё и из параметра этажа элементов: у части уровней номер не заполнен, и
        // «Этаж 1» иначе выпадает из объёмов НЧ (объекты есть, а измерения нет).
        foreach (TepElementRecord element in snapshot.Elements)
        {
            if (element.FloorNumber is int elementFloor && elementFloor != 0) floorNumbers.Add(elementFloor);
        }

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, settings, floorNumbers.ToList());
        var plateTops = new Dictionary<int, double>();
        foreach (TepSlabPlate item in plates)
        {
            if (item.TopZMeters is double top && !plateTops.ContainsKey(item.FloorNumber)) plateTops[item.FloorNumber] = top;
        }

        foreach (TepSlabPlate plate in plates)
        {
            int floorNumber = plate.FloorNumber;
            int nextFloor = floorNumber == -1 ? 1 : floorNumber + 1;
            double? height = null;
            string? heightNote = null;

            // Высота этажа — расстояние между верхними отметками плит этого и следующего этажа:
            // проверочный объём выдавливается от верха плиты, поэтому соседние объёмы должны
            // стыковаться, а не перекрываться (при сдвинутых уровнях высота по уровням больше
            // расстояния между плитами). Если плиты следующего этажа нет — разница отметок уровней;
            // у верхнего этажа следующий уровень — кровля (см. TepFloorMap.GetNextElevation).
            // Высота меньше 0,2 м — признак неверной плиты этажа (например, плита «−2» лежит
            // на одном верху с плитой −1 и даёт 0,00 м): тогда высота берётся по уровням.
            if (plate.TopZMeters is double currentTop
                && plateTops.TryGetValue(nextFloor, out double nextTop)
                && nextTop - currentTop >= MinimumPlausibleFloorHeightMeters)
            {
                height = nextTop - currentTop;
            }
            else if (floors.Find(floorNumber)?.ElevationMeters is double currentElevation
                     && floors.GetNextElevation(floorNumber) is double nextElevation
                     && nextElevation - currentElevation >= MinimumPlausibleFloorHeightMeters)
            {
                height = nextElevation - currentElevation;
                heightNote = "плиты этажа дали высоту меньше 0,2 м — высота взята по отметкам уровней";
            }

            if (height is not double heightMeters)
            {
                messages.Add("Этаж " + FloorNumberParser.Format(floorNumber)
                             + ": высота этажа по плитам и уровням меньше 0,2 м — объём не посчитан (проверьте плиту этажа).");
                continue;
            }

            if (heightNote is not null)
            {
                messages.Add("Этаж " + FloorNumberParser.Format(floorNumber) + ": " + heightNote + ".");
            }

            targets.Add(new VolumeTarget(floorNumber, plate, heightMeters));
        }

        return targets;
    }

    /// <summary>
    ///     Сообщение о приблизительном размещении проверочного объёма: уровня этажа в активном документе
    ///     нет, объём поставлен на ближайший уровень со смещением (плита ПЧ из связи при модели АР).
    /// </summary>
    private static string ApproximateMessage(int floorNumber, TepActiveLevelPlacement placement) =>
        "Этаж " + FloorNumberParser.Format(floorNumber)
        + ": в активном документе нет уровня с этим номером — проверочный объём построен на уровне «"
        + placement.Level.Name + "» со смещением " + TepValueText.Number(placement.OffsetMeters) + " м.";

    private static Floor? FindLiveSlab(Document document, TepModelSnapshot snapshot, TepSlabPlateMember member)
    {
        TepDocumentInfo? active = snapshot.Documents.FirstOrDefault(item => !item.IsLinked);
        if (active is null) return null;
        if (!string.Equals(active.Key, member.DocumentKey, StringComparison.Ordinal)) return null;
        if (member.ElementId <= 0) return null;

        try
        {
            return document.GetElement(member.ElementId.ToElementId()) as Floor;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Замкнутые контуры плиты для выдавливания: внешняя петля верхней грани у живой плиты;
    ///     у плиты из связи — только внешний контур в плане. Петли строятся на отметке плиты
    ///     (<paramref name="level" /> + <paramref name="offsetFeet" />), чтобы выдавливание начиналось
    ///     от верха плиты, а не от уровня.
    /// </summary>
    private static List<CurveLoop> ResolveLoops(
        Document document,
        TepModelSnapshot snapshot,
        TepSlabPlateMember member,
        Level level,
        double offsetFeet,
        out string source,
        out string? note)
    {
        source = "плита КР";
        note = null;

        Floor? liveSlab = FindLiveSlab(document, snapshot, member);
        if (liveSlab is not null)
        {
            List<CurveLoop> loops = ReadFaceLoops(liveSlab, level, offsetFeet, out bool geometryFailed);
            if (loops.Count > 0)
            {
                // Объём — по большому контуру: верхняя грань плиты отдаёт петли отверстий в
                // произвольном порядке, поэтому берётся петля наибольшей площади, а не первая.
                CurveLoop outerLoop = loops.Count == 1
                    ? loops[0]
                    : loops.OrderByDescending(loop => Math.Abs(LoopSignedArea(loop))).First();
                return new List<CurveLoop> { outerLoop };
            }
            if (geometryFailed) note = "геометрия плиты не прочитана, объём по контуру в плане";
        }
        else
        {
            source = "контур плиты из связи";
            note = "плита из связи, объём по контуру в плане (полилиния), приблизительно";
        }

        return ReadFootprintLoops(member.Footprint, level, offsetFeet);
    }

    /// <summary>
    ///     Петли верхней грани плиты (внешняя + отверстия), перенесённые на плоскость отметки плиты.
    ///     Порядок обхода петель сохраняется с грани: внешняя — против часовой, отверстия — по часовой.
    /// </summary>
    private static List<CurveLoop> ReadFaceLoops(Floor slab, Level level, double offsetFeet, out bool geometryFailed)
    {
        geometryFailed = false;
        var result = new List<CurveLoop>();

        IList<Reference> topFaces;
        try
        {
            topFaces = HostObjectUtils.GetTopFaces(slab);
        }
        catch (Exception)
        {
            geometryFailed = true;
            return result;
        }

        PlanarFace? face = null;
        var bestArea = -1.0;
        foreach (Reference reference in topFaces)
        {
            PlanarFace? candidate;
            try
            {
                candidate = slab.GetGeometryObjectFromReference(reference) as PlanarFace;
            }
            catch (Exception)
            {
                continue;
            }

            if (candidate is null || candidate.FaceNormal.Z <= 0.5) continue;
            if (candidate.Area <= bestArea) continue;
            face = candidate;
            bestArea = candidate.Area;
        }

        if (face is null)
        {
            geometryFailed = true;
            return result;
        }

        foreach (EdgeArray edgeArray in face.EdgeLoops)
        {
            CurveLoop? loop = BuildCurveLoop(edgeArray, level, offsetFeet);
            if (loop is not null) result.Add(loop);
        }

        return result;
    }

    private static CurveLoop? BuildCurveLoop(EdgeArray edgeArray, Level level, double offsetFeet)
    {
        var loop = new CurveLoop();
        var curves = 0;
        foreach (Edge edge in edgeArray)
        {
            try
            {
                Curve? curve = edge.AsCurve();
                if (curve is null) continue;
                loop.Append(PlaceOnLevel(curve, level, offsetFeet));
                curves++;
            }
            catch (Exception)
            {
                return null;
            }
        }

        return curves >= 3 ? loop : null;
    }

    /// <summary>
    ///     Внешний контур в плане из снимка модели (метры → футы, плоскость отметки плиты —
    ///     уровень плюс смещение).
    /// </summary>
    private static List<CurveLoop> ReadFootprintLoops(IReadOnlyList<TepPoint2>? footprint, Level level, double offsetFeet)
    {
        var result = new List<CurveLoop>();
        if (footprint is null || footprint.Count < 3) return result;

        double zFeet = level.Elevation + offsetFeet;
        var points = new List<XYZ>(footprint.Count);
        foreach (TepPoint2 point in footprint)
        {
            var xyz = new XYZ(point.X * FeetPerMeter, point.Y * FeetPerMeter, zFeet);
            if (points.Count == 0 || points[points.Count - 1].DistanceTo(xyz) > PointToleranceFeet) points.Add(xyz);
        }

        if (points.Count > 2 && points[0].DistanceTo(points[points.Count - 1]) <= PointToleranceFeet)
            points.RemoveAt(points.Count - 1);
        if (points.Count < 3) return result;

        var loop = new CurveLoop();
        for (var index = 0; index < points.Count; index++)
        {
            XYZ start = points[index];
            XYZ end = points[(index + 1) % points.Count];
            if (start.DistanceTo(end) <= PointToleranceFeet) continue;
            try
            {
                loop.Append(Line.CreateBound(start, end));
            }
            catch (Exception)
            {
                // Вырожденный участок контура — остальные участки всё равно замкнут петлю.
            }
        }

        if (loop.NumberOfCurves() >= 3) result.Add(loop);
        return result;
    }

    /// <summary>Переносит кривую на плоскость отметки плиты (уровень плюс смещение), сохраняя дуги.</summary>
    private static Curve PlaceOnLevel(Curve curve, Level level, double offsetFeet)
    {
        try
        {
            double delta = level.Elevation + offsetFeet - curve.GetEndPoint(0).Z;
            if (Math.Abs(delta) < 1e-6) return curve;
            return curve.CreateTransformed(Transform.CreateTranslation(new XYZ(0, 0, delta)));
        }
        catch (Exception)
        {
            return curve;
        }
    }

    /// <summary>
    ///     Строит объём этажа по контурам плиты: сначала пробует выдавить все петли разом (плита с
    ///     отверстиями), а если Revit отклоняет такой контур — выдавливает внешнюю петлю и вычитает
    ///     отверстия по одному. Объём-проверка получается равным площади плиты × высоте этажа с
    ///     точностью до невычтённых отверстий (о них сообщается в примечании).
    /// </summary>
    private static Solid? CreateVolumeSolid(IReadOnlyList<CurveLoop> loops, double heightFeet, out string? note)
    {
        note = null;
        if (loops.Count == 0) return null;

        if (loops.Count > 1)
        {
            try
            {
                return GeometryCreationUtilities.CreateExtrusionGeometry(loops.ToList(), XYZ.BasisZ, heightFeet);
            }
            catch (Exception)
            {
                // Revit не принял плиту с отверстиями целиком — вычитаем их по одному.
            }
        }

        CurveLoop? outer = loops
            .OrderByDescending(loop => Math.Abs(LoopSignedArea(loop)))
            .FirstOrDefault();
        if (outer is null) return null;

        Solid solid;
        try
        {
            solid = GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { outer }, XYZ.BasisZ, heightFeet);
        }
        catch (Exception)
        {
            return null;
        }

        var failedHoles = 0;
        foreach (CurveLoop hole in loops)
        {
            if (ReferenceEquals(hole, outer)) continue;
            try
            {
                Solid holeSolid = GeometryCreationUtilities.CreateExtrusionGeometry(
                    new List<CurveLoop> { hole }, XYZ.BasisZ, heightFeet);
                solid = BooleanOperationsUtils.ExecuteBooleanOperation(solid, holeSolid, BooleanOperationsType.Difference);
            }
            catch (Exception)
            {
                failedHoles++;
            }
        }

        if (failedHoles > 0)
        {
            note = "объём построен без " + failedHoles + " отверстия(й) плиты — проверочный элемент немного больше расчётного";
        }

        try
        {
            return solid.Volume > 0 ? solid : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Ориентировочная подписанная площадь петли (для выбора внешней петли плиты).</summary>
    private static double LoopSignedArea(CurveLoop loop)
    {
        var points = new List<XYZ>();
        foreach (Curve curve in loop)
        {
            IList<XYZ> tessellated;
            try
            {
                tessellated = curve.Tessellate();
            }
            catch (Exception)
            {
                continue;
            }

            foreach (XYZ point in tessellated)
            {
                if (points.Count == 0 || points[points.Count - 1].DistanceTo(point) > PointToleranceFeet) points.Add(point);
            }
        }

        var area = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            XYZ current = points[index];
            XYZ next = points[(index + 1) % points.Count];
            area += current.X * next.Y - next.X * current.Y;
        }

        return area / 2;
    }

    private static ElementId? GetGenericModelCategoryId(Document document)
    {
        try
        {
            Category? category = document.Settings.Categories.get_Item(BuiltInCategory.OST_GenericModel);
            return category?.Id;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static List<DirectShape> FindVolumeShapes(Document document)
    {
        try
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(DirectShape))
                .Cast<DirectShape>()
                .Where(IsVolumeShape)
                .ToList();
        }
        catch (Exception)
        {
            return new List<DirectShape>();
        }
    }

    private static bool IsVolumeShape(DirectShape shape)
    {
        try
        {
            Parameter? comments = shape.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            return comments is not null
                   && comments.StorageType == StorageType.String
                   && string.Equals(comments.AsString(), CommentsMarker, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string? ReadShapeMark(DirectShape shape)
    {
        try
        {
            return shape.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string BuildShapeKey(int floorNumber, long slabElementId) =>
        floorNumber.ToString(CultureInfo.InvariantCulture) + ":" + slabElementId.ToString(CultureInfo.InvariantCulture);

    /// <summary>«Марка» проверочного объёма: код позиции и ключ «этаж:id плиты».</summary>
    private static string BuildMark(TepCheckElementCode code, string key) =>
        MarkPrefix + code.Code + " · " + key;

    /// <summary>Записывает «Марку» проверочного объёма; ошибка записи не прерывает построение.</summary>
    private static void ApplyShapeMark(DirectShape shape, TepCheckElementCode code, string key)
    {
        try
        {
            shape.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.Set(BuildMark(code, key));
        }
        catch (Exception)
        {
            // Марка необязательна: элемент уже помечен «Комментариями» и типом позиции.
        }
    }

    /// <summary>
    ///     Ключ проверочного объёма из «Марки»: марки прежних версий (без кода позиции) тоже
    ///     разбираются, чтобы элементы прошлых прогонов переиспользовались, а не перестраивались.
    /// </summary>
    private static bool TryParseShapeMark(string? mark, out string? key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(mark)) return false;

        if (mark!.StartsWith(MarkPrefix, StringComparison.Ordinal))
        {
            string value = mark.Substring(MarkPrefix.Length).Trim();
            int separator = value.IndexOf(" · ", StringComparison.Ordinal);
            if (separator < 0) return false;
            value = value.Substring(separator + 3).Trim();
            key = value.Length == 0 ? null : value;
            return key is not null;
        }

        if (mark.StartsWith(LegacyMarkPrefix, StringComparison.Ordinal))
        {
            string value = mark.Substring(LegacyMarkPrefix.Length).Trim();
            key = value.Length == 0 ? null : value;
            return key is not null;
        }

        return false;
    }

    /// <summary>Код проверочного объёма этажа: НЧ — 777.13, ПЧ — 777.14.</summary>
    private static TepCheckElementCode CodeOf(
        VolumeTarget target,
        TepCheckElementCode aboveCode,
        TepCheckElementCode undergroundCode) =>
        target.FloorNumber < 0 ? undergroundCode : aboveCode;

    /// <summary>Тип переиспользуемого объёма не соответствует типу позиции его этажа.</summary>
    private static bool HasOtherType(
        DirectShape shape,
        VolumeTarget target,
        DirectShapeType? aboveType,
        DirectShapeType? undergroundType)
    {
        DirectShapeType? expected = target.FloorNumber < 0 ? undergroundType : aboveType;
        try
        {
            return expected is null || shape.GetTypeId() != expected.Id;
        }
        catch (Exception)
        {
            return true;
        }
    }

    /// <summary>
    ///     Удаляет проверочные объёмы: одним вызовом <see cref="Document.Delete(System.Collections.Generic.ICollection{ElementId})" />,
    ///     при ошибке — по одному (удаление по одному в большой модели слишком медленное).
    /// </summary>
    private static int DeleteShapes(Document document, IReadOnlyList<DirectShape> shapes)
    {
        if (shapes.Count == 0) return 0;

        var ids = new List<ElementId>(shapes.Count);
        foreach (DirectShape shape in shapes)
        {
            try
            {
                ids.Add(shape.Id);
            }
            catch (Exception)
            {
                // Элемент уже удалён — его id не нужен.
            }
        }

        if (ids.Count == 0) return 0;

        try
        {
            return document.Delete(ids).Count;
        }
        catch (Exception)
        {
            // Массовое удаление не прошло — удаляем по одному.
        }

        var removed = 0;
        foreach (ElementId id in ids)
        {
            try
            {
                document.Delete(id);
                removed++;
            }
            catch (Exception)
            {
                // Элемент уже удалён пользователем — не повод падать.
            }
        }

        return removed;
    }

    /// <summary>
    ///     Переводит переиспользуемые проверочные объёмы на тип позиции («ТЭП 777.13» для надземных
    ///     этажей, «ТЭП 777.14» для подземных). Возвращает число переведённых; тип у DirectShape
    ///     меняется через <see cref="DirectShape.SetTypeId" />.
    /// </summary>
    private static int RetypeShapes(
        IReadOnlyList<(DirectShape Shape, VolumeTarget Target, string Key)> shapes,
        DirectShapeType? aboveType,
        DirectShapeType? undergroundType)
    {
        var retyped = 0;
        foreach ((DirectShape shape, VolumeTarget target, _) in shapes)
        {
            DirectShapeType? expected = target.FloorNumber < 0 ? undergroundType : aboveType;
            if (expected is null) continue;

            try
            {
                if (shape.GetTypeId() == expected.Id) continue;
                shape.SetTypeId(expected.Id);
                retyped++;
            }
            catch (Exception)
            {
                // Объём не удалось перевести на тип — комментарий и марка всё равно помечают элемент.
            }
        }

        return retyped;
    }

    /// <summary>
    ///     Объём этажа, ради которого строится проверочный элемент-объём, м³: площадь плиты по внешнему
    ///     контуру × высота этажа. Это значение пишется в «Demo_Примечание» проверочного объёма.
    /// </summary>
    private static double FloorVolumeCubicMeters(VolumeTarget target) =>
        target.Plate.OuterContourAreaSquareMeters * target.HeightMeters;

    private static TepFloorVolumeMeasure CreateMeasure(
        VolumeTarget target,
        IReadOnlyList<long> createdElementIds,
        string? source,
        string? note)
    {
        double area = target.Plate.AreaSquareMeters;
        double outerArea = target.Plate.OuterContourAreaSquareMeters;

        // Строительный объём считается по внешнему контуру плиты: отверстия и внутренние вырезы
        // не вычитаются (значение и проверочная геометрия — «по большому контуру»).
        return new TepFloorVolumeMeasure(
            target.Plate.Anchor.DocumentKey,
            target.Plate.Members.Select(member => member.ElementId).ToList(),
            target.FloorNumber,
            target.Plate.LevelName,
            area,
            target.HeightMeters,
            outerArea * target.HeightMeters,
            createdElementIds,
            source ?? "плита КР",
            string.IsNullOrWhiteSpace(note) ? null : note,
            target.Plate.Anchor.Corpus,
            outerArea);
    }

    /// <summary>Плита КР этажа и высота этажа для построения проверочных объёмов.</summary>
    private readonly struct VolumeTarget
    {
        public VolumeTarget(int floorNumber, TepSlabPlate plate, double heightMeters)
        {
            FloorNumber = floorNumber;
            Plate = plate;
            HeightMeters = heightMeters;
        }

        /// <summary>Номер этажа (уровня).</summary>
        public int FloorNumber { get; }

        /// <summary>Плита КР этажа из снимка модели.</summary>
        public TepSlabPlate Plate { get; }

        /// <summary>Высота этажа (расстояние до следующего уровня), м.</summary>
        public double HeightMeters { get; }
    }

    /// <summary>
    ///     Работа по плитам этажа, для которых не нашлось готовых проверочных объёмов: что построить,
    ///     на каком уровне и с каким смещением от него, и какие объёмы уже переиспользованы.
    /// </summary>
    private sealed class VolumeCreation
    {
        public VolumeCreation(
            VolumeTarget target,
            Level level,
            double offsetFeet,
            IReadOnlyList<TepSlabPlateMember> missingMembers,
            IReadOnlyList<long> reusedShapeIds)
        {
            Target = target;
            Level = level;
            OffsetFeet = offsetFeet;
            MissingMembers = missingMembers;
            ReusedShapeIds = reusedShapeIds;
        }

        /// <summary>Плита этажа и высота этажа.</summary>
        public VolumeTarget Target { get; }

        /// <summary>Уровень, на котором строятся проверочные объёмы.</summary>
        public Level Level { get; }

        /// <summary>
        ///     Смещение контуров объёма от плоскости уровня, футы: ноль при точном уровне этажа,
        ///     разница отметок — когда объём ставится на ближайший уровень (плита из связи).
        /// </summary>
        public double OffsetFeet { get; }

        /// <summary>Плиты, для которых проверочный объём ещё не построен.</summary>
        public IReadOnlyList<TepSlabPlateMember> MissingMembers { get; }

        /// <summary>Id уже существующих проверочных объёмов этих плит.</summary>
        public IReadOnlyList<long> ReusedShapeIds { get; }
    }
}
