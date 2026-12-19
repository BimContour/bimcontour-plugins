using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Cutoff.Models;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Строит внутреннюю пожарную отсечку по границам 3D-объёмов помещений: находит отрезки вдоль
///     внутренних стен на каждом этаже и ставит по ним экземпляры семейства «каркас несущий» с
///     квадратным профилем внутри объёма помещения. Алгоритм перенесён из прежней редакции
///     (<c>FireCutoffFraming</c>: <c>Audit</c> + <c>CreatePrototype</c>, внутренняя часть).
/// </summary>
/// <remarks>
///     <para>
///         Операция выполняется на Revit-потоке и не должна вызываться из WPF-потока окна. Этажи идут
///         по возрастанию низа: контекст нового этажа — объёмы предыдущего и текущего этажа (нужны для
///         снятия дубля «верх нижнего = низ верхнего»), а запись — одной транзакцией на этаж, как в
///         исходных скриптах (<c>rebuild_internal_cutoff_floor.py</c>).
///     </para>
///     <para>
///         Пересоздание: первый этаж, на котором нашлись оси, удаляет все внутренние отсечки плагина;
///         остальные удаляют только отсечки своих объёмов-источников (<c>source=&lt;id&gt;</c> в
///         комментарии). Прошлые отсечки других этажей при этом не страдают.
///     </para>
/// </remarks>
public sealed class InternalCutoffService
{
    private const string VerticalSkippedKey = "vertical_skipped_by_setting";

    private readonly WorksetService _worksets;

    /// <summary>Создаёт сервис внутренней отсечки.</summary>
    /// <param name="worksets">Работа с рабочими наборами модели.</param>
    public InternalCutoffService(WorksetService worksets)
        => _worksets = worksets ?? throw new ArgumentNullException(nameof(worksets));

    /// <summary>Проверяет этажи и находит отрезки внутренней отсечки без записи в модель.</summary>
    /// <param name="document">Документ модели.</param>
    /// <param name="options">Параметры операции.</param>
    /// <param name="progress">Отчёт о прогрессе: сообщение, обработано, всего.</param>
    public CutoffAuditResult Audit(Document document, InternalCutoffOptions options, Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var messages = new List<string>();
        // Источники внутренней отсечки — только объёмы, поднимающиеся выше нуля (как в источнике:
        // above_ground_only=true у сбора объёмов для отсечек); настройка «только надземные» относится
        // к шагам 1–2 и здесь не применяется.
        var floors = CutoffFramingCore.InternalFloors(document, aboveGroundOnly: true, options.LevelIds,
            options.ExcludeRoomNames, messages);
        var context = CutoffFramingCore.CutoffContext.Collect(document, messages, options.ExteriorFacadesOnly,
            CutoffFramingCore.ParseExcludedFacadeComments(options.ExcludeFacadeComments), options.ExcludeRoomNames);
        var slabs = OverheadSlabIndex.Build(document);
        var floorRows = new List<CutoffFloorAuditRow>();
        var segmentRows = new List<CutoffSegmentRow>();
        var byKind = new Dictionary<string, int>(StringComparer.Ordinal);
        var excluded = new Dictionary<string, int>(StringComparer.Ordinal);
        var facadeFaces = 0;
        var totalLength = 0.0;

        for (var index = 0; index < floors.Count; index++)
        {
            var floor = floors[index];
            progress?.Invoke(
                string.Format(CultureInfo.CurrentCulture, "Этаж {0} мм: поиск осей…",
                    CutoffFramingCore.FormatMillimetres(floor.BottomZMm)),
                index, floors.Count);

            var find = FindForFloor(document, options, context, floors, index, slabs);
            facadeFaces += find.FacadeFaces;
            MergeCounts(excluded, find.Excluded);
            MergeCounts(byKind, CutoffFramingCore.KindCounts(find.Segments));
            totalLength += CutoffFramingCore.TotalLengthMm(find.Segments);
            segmentRows.AddRange(CutoffFramingCore.SegmentRows(find.Segments, floor.BottomZMm));
            floorRows.Add(new CutoffFloorAuditRow
            {
                BottomZMm = floor.BottomZMm,
                LevelId = floor.LevelIds.Count > 0 ? floor.LevelIds[0] : 0,
                LevelName = floor.LevelName,
                SourceCount = floor.Sources.Count,
                Segments = find.Segments.Count,
                LengthMm = CutoffFramingCore.TotalLengthMm(find.Segments),
                FacadeFaces = find.FacadeFaces,
                ByKind = CutoffFramingCore.KindCounts(find.Segments),
                Excluded = CutoffFramingCore.ExcludedCounts(find)
            });
        }

        progress?.Invoke("Проверка завершена.", floors.Count, floors.Count);
        if (excluded.TryGetValue(VerticalSkippedKey, out var skippedVerticalSegments) && skippedVerticalSegments > 0)
        {
            messages.Add("Вертикальные отрезки не строятся (настройка «Только горизонтальные»): "
                         + skippedVerticalSegments + ".");
        }

        if (excluded.TryGetValue("horizontal_top_lowered_to_slab", out var loweredTops) && loweredTops > 0)
        {
            messages.Add("Верхние отрезки опущены под перекрытие (верх объёма заходил в плиту): "
                         + loweredTops + ".");
        }

        return new CutoffAuditResult
        {
            FloorCount = floors.Count,
            Segments = segmentRows,
            Floors = floorRows,
            TotalLengthMm = Math.Round(totalLength, 1),
            ByKind = byKind,
            Excluded = excluded,
            ExcludedText = string.Join("; ", excluded.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + ": " + pair.Value)),
            FacadeFaces = facadeFaces,
            Messages = messages,
            Warnings = CutoffFramingCore.WarningCount(document)
        };
    }

    /// <summary>Строит внутреннюю отсечку по этажам (отдельная транзакция на этаж).</summary>
    /// <param name="document">Документ модели.</param>
    /// <param name="options">Параметры операции.</param>
    /// <param name="progress">Отчёт о прогрессе: сообщение, обработано, всего.</param>
    public CutoffBuildResult Build(Document document, InternalCutoffOptions options, Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (document.IsReadOnly)
        {
            throw new InvalidOperationException(
                "Документ открыт только для чтения — строить внутреннюю отсечку нельзя.");
        }

        var messages = new List<string>();
        // Источники внутренней отсечки — только объёмы, поднимающиеся выше нуля (как в источнике:
        // above_ground_only=true у сбора объёмов для отсечек); настройка «только надземные» относится
        // к шагам 1–2 и здесь не применяется.
        var floors = CutoffFramingCore.InternalFloors(document, aboveGroundOnly: true, options.LevelIds,
            options.ExcludeRoomNames, messages);
        var warningsBefore = CutoffFramingCore.WarningCount(document);
        var rows = new List<CutoffFloorBuildRow>();
        if (floors.Count == 0)
        {
            return new CutoffBuildResult
            {
                Floors = rows,
                WarningsBefore = warningsBefore,
                WarningsAfter = CutoffFramingCore.WarningCount(document),
                Messages = messages
            };
        }

        // Сначала рабочий набор (может включить режим совместной работы и упасть), затем создание
        // семейства: иначе при ошибке набора в модели осталось бы загруженное семейство.
        var worksetId = _worksets.EnsureWorkset(document, options.WorksetName, options.EnableWorksharingIfNeeded);

        // Размер профиля фиксирован, как в источнике: семейство Demo_FireCutoff_Rect50_v1 — квадрат 50×50.
        var symbol = CutoffFramingCore.EnsureInternalSymbol(document, CutoffDefaults.InternalLegMm / 304.8);
        messages.Add("Профиль внутренней отсечки фиксирован: "
                     + CutoffFramingCore.FormatMillimetres(CutoffDefaults.InternalLegMm) + "×"
                     + CutoffFramingCore.FormatMillimetres(CutoffDefaults.InternalLegMm)
                     + " мм (как в источнике; размеры из настроек не используются).");

        var context = CutoffFramingCore.CutoffContext.Collect(document, messages, options.ExteriorFacadesOnly,
            CutoffFramingCore.ParseExcludedFacadeComments(options.ExcludeFacadeComments), options.ExcludeRoomNames);
        var slabs = OverheadSlabIndex.Build(document);

        // Полное удаление прежних внутренних отсечек — только при полном прогоне (как в источнике).
        // При фильтре уровней чужие этажи не трогаются: удаляются лишь отсечки источников выбранных
        // этажей (маркер source=<id>), иначе отсечки этажей вне фильтра исчезли бы без пересборки.
        var levelFilter = options.LevelIds is { Count: > 0 };
        var deleteAll = options.ReplaceExisting && !levelFilter;
        var skippedVerticals = 0;
        var loweredTops = 0;

        using (RevitContext.BeginDialogSuppressionScope(TaskDialogResult.Ok))
        {
            for (var index = 0; index < floors.Count; index++)
            {
                var floor = floors[index];
                progress?.Invoke(
                    string.Format(CultureInfo.CurrentCulture, "Этаж {0} мм: построение отсечки…",
                        CutoffFramingCore.FormatMillimetres(floor.BottomZMm)),
                    index, floors.Count);

                var find = FindForFloor(document, options, context, floors, index, slabs);
                if (find.Excluded.TryGetValue(VerticalSkippedKey, out var skipped)) skippedVerticals += skipped;
                if (find.Excluded.TryGetValue("horizontal_top_lowered_to_slab", out var lowered)) loweredTops += lowered;
                if (find.Segments.Count == 0)
                {
                    rows.Add(new CutoffFloorBuildRow
                    {
                        BottomZMm = floor.BottomZMm,
                        Planned = 0,
                        Status = CutoffFloorStatus.SkippedNoSegments,
                        Messages = new[] { "Оси отсечки не найдены — этаж пропущен." }
                    });
                    continue;
                }

                IReadOnlyList<long> deleteSourceIds = options.ReplaceExisting ? floor.SourceIds : Array.Empty<long>();
                try
                {
                    var row = CutoffFramingCore.BuildInternalFloor(document, options, symbol, _worksets, worksetId,
                        find.Segments, floor.BottomZMm, deleteSourceIds, deleteAll, context, messages);
                    if (row.Status == CutoffFloorStatus.Created) deleteAll = false;
                    rows.Add(row);
                }
                catch (Exception exception)
                {
                    rows.Add(new CutoffFloorBuildRow
                    {
                        BottomZMm = floor.BottomZMm,
                        Planned = find.Segments.Count,
                        Status = CutoffFloorStatus.Error,
                        Error = exception.Message
                    });
                }
            }
        }

        if (skippedVerticals > 0)
        {
            messages.Add("Вертикальные отрезки не строятся (настройка «Только горизонтальные»): "
                         + skippedVerticals + ".");
        }

        if (loweredTops > 0)
        {
            messages.Add("Верхние отрезки опущены под перекрытие (верх объёма заходил в плиту): "
                         + loweredTops + ".");
        }

        // Полный прогон с пересозданием, но по наружным фасадам отрезков не нашлось (например, в
        // модели только внутренние витражи): удаляем прежние внутренние отсечки, чтобы внутри здания
        // не остались отсечки, построенные по внутренним витражам/перегородкам.
        if (deleteAll && rows.Sum(row => row.Created) == 0)
        {
            try
            {
                var deleted = CutoffFramingCore.RemoveAllInternalCutoffs(document);
                if (deleted > 0)
                {
                    messages.Add("По наружным фасадам отрезков не найдено: прежние внутренние отсечки удалены ("
                                 + deleted + ").");
                }
            }
            catch (Exception exception)
            {
                messages.Add("Не удалось удалить прежние внутренние отсечки: " + exception.Message);
            }
        }

        if (worksetId != WorksetId.InvalidWorksetId && rows.Sum(row => row.Created) > 0)
        {
            messages.Add($"Отсечки назначены в рабочий набор «{options.WorksetName.Trim()}».");
        }

        if (levelFilter && options.ReplaceExisting)
        {
            var selectedSources = floors.SelectMany(floor => floor.SourceIds).ToList();
            var outside = CutoffFramingCore.CountCutoffsOutsideSources(document,
                CutoffFramingCore.InternalFamilyPrefix, selectedSources);
            if (outside > 0)
            {
                messages.Add($"Фильтр уровней: отсечки других этажей не удалялись (вне выбранных этажей осталось: {outside}).");
            }
        }

        progress?.Invoke("Построение завершено.", floors.Count, floors.Count);
        return new CutoffBuildResult
        {
            Floors = rows,
            Elements = rows.Sum(row => row.Created),
            NativeLengthMm = Math.Round(rows.Sum(row => row.NativeLengthMm), 1),
            OrientationFailures = rows.Sum(row => row.OrientationFailures),
            WarningsBefore = warningsBefore,
            WarningsAfter = CutoffFramingCore.WarningCount(document),
            Messages = messages
        };
    }

    /// <summary>
    ///     Ищет оси этажа: контекст — объёмы предыдущего и текущего этажа, результат фильтруется по
    ///     целевому этажу (как <c>target_source_ids</c> в источнике).
    /// </summary>
    private static CutoffFramingCore.FindResult FindForFloor(
        Document document,
        InternalCutoffOptions options,
        CutoffFramingCore.CutoffContext context,
        IReadOnlyList<CutoffFramingCore.InternalFloor> floors,
        int index,
        OverheadSlabIndex slabs)
    {
        var floor = floors[index];
        var contextSources = new List<Element>();
        if (index > 0) contextSources.AddRange(floors[index - 1].Sources);
        contextSources.AddRange(floor.Sources);

        var find = CutoffFramingCore.FindInternal(document, contextSources,
            options.WallToleranceMm / 304.8,
            options.SupportToleranceMm / 304.8,
            options.DeduplicateInterstory,
            context);

        var targetIds = new HashSet<long>(floor.SourceIds);
        find.Segments.RemoveAll(segment => !targetIds.Contains(segment.EnvelopeSourceId));

        // Настройка «только горизонтальные»: вертикальные отрезки идут по примыканиям фасада к
        // внутренним стенам/простенкам и колоннам и внутри помещений выглядят лишними. Считаем их
        // в диагностику, чтобы пользователь видел, сколько отброшено.
        if (options.HorizontalOnly)
        {
            var verticals = find.Segments.RemoveAll(segment =>
                segment.Kind.StartsWith("vertical", StringComparison.OrdinalIgnoreCase));
            if (verticals > 0) find.Excluded[VerticalSkippedKey] = verticals;
        }

        // Соседние помещения дают отдельные отрезки по общему фасаду: склеиваем их в одну линию,
        // чтобы в модели не было десятков элементов на визуально одну линию отсечки. Верхние линии
        // опускаем под перекрытие уже после склейки: проверяется несколько точек по всей длине.
        CutoffFramingCore.MergeInternalHorizontalSegments(find);
        CutoffFramingCore.LowerHorizontalTopsToSlabUnderside(find, slabs);

        // Грани считаем только по целевым источникам этажа: контекст (предыдущий этаж) в отчёт
        // не входит, иначе грани этажа N суммировались бы и на этаже N, и как контекст на N+1.
        var targetFaces = 0;
        foreach (var sourceId in floor.SourceIds)
        {
            if (find.FacesBySource.TryGetValue(sourceId, out var faces)) targetFaces += faces;
        }

        find.FacadeFaces = targetFaces;
        return find;
    }

    /// <summary>Складывает счётчики причин/видов в общий словарь прогона.</summary>
    private static void MergeCounts(Dictionary<string, int> target, IReadOnlyDictionary<string, int> source)
    {
        foreach (var pair in source)
        {
            target.TryGetValue(pair.Key, out var count);
            target[pair.Key] = count + pair.Value;
        }
    }
}
