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
///     Строит внешнюю пожарную отсечку по контуру (периметру) витражей: берёт элементы, у типа
///     которых параметр «Код по классификатору» содержит код фасада, строит по их внешнему контуру
///     оси (низ, верх и вертикальные торцы) и ставит по ним экземпляры семейства «каркас несущий»
///     с квадратным профилем. Контур смещается наружу от здания — отсечка стоит с внешней стороны.
/// </summary>
/// <remarks>
///     <para>
///         Источник витражей — загруженная связь с фасадной моделью (выбирается по части имени; при
///         нескольких подходящих связях нужна часть имени), иначе текущий документ. Для стены контур
///         строится по её оси (низ, верх и торцы), для остальных элементов — по внешней грани;
///         внешняя сторона определяется по помещениям текущего документа, для стены — по её наружной
///         стороне, иначе по направлению от центра здания.
///     </para>
///     <para>
///         Внутренняя и внешняя отсечки не исключают друг друга: совпадения с внутренней не
///         проверяются и не удаляются — рядом с внутренней отсечкой внешняя остаётся (она стоит
///         снаружи здания). В комментарии каждого элемента записано, по каким витражам он построен
///         (<c>curtain=Id…</c>).
///     </para>
///     <para>
///         Операция выполняется на Revit-потоке; запись — одной транзакцией на этаж, предупреждения
///         Revit на время транзакции удаляются, «Примыкание в начале/в конце» обнуляются, сечение
///         центрировано, поэтому перебор поворотов (в отличие от внутренней отсечки) не нужен.
///     </para>
/// </remarks>
public sealed class ExternalCutoffService
{
    private readonly WorksetService _worksets;

    /// <summary>Создаёт сервис внешней отсечки.</summary>
    /// <param name="worksets">Работа с рабочими наборами модели.</param>
    public ExternalCutoffService(WorksetService worksets)
        => _worksets = worksets ?? throw new ArgumentNullException(nameof(worksets));

    /// <summary>Проверяет этажи и находит оси внешней отсечки без записи в модель.</summary>
    /// <param name="document">Документ модели.</param>
    /// <param name="options">Параметры операции.</param>
    /// <param name="progress">Отчёт о прогрессе: сообщение, обработано, всего.</param>
    public CutoffAuditResult Audit(Document document, ExternalCutoffOptions options, Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var messages = new List<string>();
        var floors = CutoffFramingCore.ExternalFloors(document, options.FacadeLinkNameContains, options.FacadeCode,
            options.LevelIds, messages, CutoffFramingCore.ParseExcludedFacadeComments(options.ExcludeFacadeComments),
            options.OutsideOffsetMm, options.InsideOffsetMm);
        AddModeMessages(messages, options);

        var floorRows = new List<CutoffFloorAuditRow>();
        var segmentRows = new List<CutoffSegmentRow>();
        var byKind = new Dictionary<string, int>(StringComparer.Ordinal);
        var excluded = new Dictionary<string, int>(StringComparer.Ordinal);
        var totalLength = 0.0;
        var seenLines = new CutoffFramingCore.ExternalLineRegistry();

        for (var index = 0; index < floors.Count; index++)
        {
            var floor = floors[index];
            progress?.Invoke(
                string.Format(CultureInfo.CurrentCulture, "Этаж {0} мм: поиск контура…",
                    CutoffFramingCore.FormatMillimetres(floor.BottomZMm)),
                index, floors.Count);

            var find = CutoffFramingCore.FindExternal(floor);
            CutoffFramingCore.RemoveDuplicateContourSegments(find, seenLines);
            MergeCounts(excluded, find.Excluded);
            MergeCounts(byKind, CutoffFramingCore.KindCounts(find.Segments));
            var lengthMm = CutoffFramingCore.TotalLengthMm(find.Segments);
            totalLength += lengthMm;
            segmentRows.AddRange(CutoffFramingCore.SegmentRows(find.Segments, floor.BottomZMm));
            floorRows.Add(new CutoffFloorAuditRow
            {
                BottomZMm = floor.BottomZMm,
                LevelId = floor.LevelId,
                LevelName = floor.LevelName,
                SourceCount = floor.Sources.Count,
                Segments = find.Segments.Count,
                LengthMm = lengthMm,
                ByKind = CutoffFramingCore.KindCounts(find.Segments),
                Excluded = CutoffFramingCore.ExcludedCounts(find)
            });
        }

        progress?.Invoke("Проверка завершена.", floors.Count, floors.Count);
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
            Messages = messages,
            Warnings = CutoffFramingCore.WarningCount(document)
        };
    }

    /// <summary>Строит внешнюю отсечку по этажам (отдельная транзакция на этаж).</summary>
    /// <param name="document">Документ модели.</param>
    /// <param name="options">Параметры операции.</param>
    /// <param name="progress">Отчёт о прогрессе: сообщение, обработано, всего.</param>
    public CutoffBuildResult Build(Document document, ExternalCutoffOptions options, Action<string, int, int>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (document.IsReadOnly)
        {
            throw new InvalidOperationException(
                "Документ открыт только для чтения — строить внешнюю отсечку нельзя.");
        }

        var messages = new List<string>();
        var floors = CutoffFramingCore.ExternalFloors(document, options.FacadeLinkNameContains, options.FacadeCode,
            options.LevelIds, messages, CutoffFramingCore.ParseExcludedFacadeComments(options.ExcludeFacadeComments),
            options.OutsideOffsetMm, options.InsideOffsetMm);
        AddModeMessages(messages, options);
        var warningsBefore = CutoffFramingCore.WarningCount(document);
        var rows = new List<CutoffFloorBuildRow>();
        var levelFilter = options.LevelIds is { Count: > 0 };
        if (floors.Count == 0)
        {
            // Полный прогон с пересозданием: витражей с контуром нет — прежние внешние отсечки
            // плагина не должны оставаться в модели (чистая пересборка, как у внутренней отсечки).
            if (options.ReplaceExisting && !levelFilter)
            {
                var deleted = CutoffFramingCore.RemoveAllExternalCutoffs(document);
                if (deleted > 0)
                    messages.Add("Витражей с контуром не найдено — прежние внешние отсечки плагина удалены: " + deleted + ".");
            }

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

        // Секция фиксирована, как в источнике: Demo_ExternalFireCutoff_Rect30_Centered_v2 — квадрат 30×30.
        var symbol = CutoffFramingCore.EnsureExternalSymbol(document, CutoffDefaults.ExternalSectionMm / 304.8);
        messages.Add("Сечение внешней отсечки фиксировано: "
                     + CutoffFramingCore.FormatMillimetres(CutoffDefaults.ExternalSectionMm) + "×"
                     + CutoffFramingCore.FormatMillimetres(CutoffDefaults.ExternalSectionMm)
                     + " мм (как в источнике; размеры из настроек не используются).");

        var levels = CutoffFramingCore.DocumentLevels(document);

        // Полное удаление прежних внешних отсечек — только при полном прогоне (как в источнике).
        // При фильтре уровней чужие этажи не трогаются: удаляются лишь отсечки витражей выбранных
        // этажей (маркер source=<id>).
        var deleteAll = options.ReplaceExisting && !levelFilter;
        var seenLines = new CutoffFramingCore.ExternalLineRegistry();

        using (RevitContext.BeginDialogSuppressionScope(TaskDialogResult.Ok))
        {
            for (var index = 0; index < floors.Count; index++)
            {
                var floor = floors[index];
                progress?.Invoke(
                    string.Format(CultureInfo.CurrentCulture, "Этаж {0} мм: построение отсечки…",
                        CutoffFramingCore.FormatMillimetres(floor.BottomZMm)),
                    index, floors.Count);

                var find = CutoffFramingCore.FindExternal(floor);
                CutoffFramingCore.RemoveDuplicateContourSegments(find, seenLines);
                if (find.Segments.Count == 0)
                {
                    // Контура на этаже нет: удаляем прежние отсечки его витражей, чтобы не остались
                    // дубли от прошлого прогона (полная пересборка чистит всё, фильтр — только свои этажи).
                    var deletedPrevious = options.ReplaceExisting
                        ? CutoffFramingCore.RemoveExternalForSources(document, floor.SourceIds)
                        : 0;
                    rows.Add(new CutoffFloorBuildRow
                    {
                        BottomZMm = floor.BottomZMm,
                        Planned = 0,
                        DeletedPrevious = deletedPrevious,
                        Status = CutoffFloorStatus.SkippedNoSegments,
                        Messages = new[] { "Контур отсечки не найден — этаж пропущен." }
                    });
                    continue;
                }

                IReadOnlyList<long> deleteSourceIds = options.ReplaceExisting ? floor.SourceIds : Array.Empty<long>();
                try
                {
                    var row = CutoffFramingCore.BuildExternalFloor(document, symbol, _worksets, worksetId,
                        find.Segments, floor.BottomZMm, deleteSourceIds, deleteAll, levels, messages);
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

        // Ни одного этажа не построено (все пропущены) — полный прогон с пересозданием должен
        // оставить модель без прежних внешних отсечек плагина. При ошибках этажей не удаляем:
        // старые отсечки лучше оставить, чем потерять их из-за неудачной транзакции.
        var anyError = rows.Any(row => row.Status == CutoffFloorStatus.Error);
        if (deleteAll && options.ReplaceExisting && !anyError)
        {
            var deleted = CutoffFramingCore.RemoveAllExternalCutoffs(document);
            if (deleted > 0)
                messages.Add("Витражей с контуром не найдено — прежние внешние отсечки плагина удалены: " + deleted + ".");
        }

        if (worksetId != WorksetId.InvalidWorksetId && rows.Sum(row => row.Created) > 0)
        {
            messages.Add($"Отсечки назначены в рабочий набор «{options.WorksetName.Trim()}».");
        }

        if (levelFilter && options.ReplaceExisting)
        {
            var selectedSources = floors.SelectMany(floor => floor.SourceIds).ToList();
            var outside = CutoffFramingCore.CountCutoffsOutsideSources(document,
                CutoffFramingCore.ExternalFamilyPrefix, selectedSources);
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
    ///     Примечания о режиме: отсечка строится по контуру витражей, профиль фиксирован и смещён
    ///     наружу, совпадения с внутренней отсечкой не исключаются.
    /// </summary>
    private static void AddModeMessages(List<string> messages, ExternalCutoffOptions options)
    {
        var code = string.IsNullOrWhiteSpace(options.FacadeCode) ? CutoffDefaults.FacadeCode : options.FacadeCode.Trim();
        messages.Add("Внешняя отсечка строится по контуру (периметру) витражей — элементов, у типа которых "
                     + "«Код по классификатору» содержит «" + code + "»: низ, верх и вертикальные торцы.");
        messages.Add("Ось отсечки смещена наружу от внешней грани витража: половина профиля + зазор "
                     + CutoffFramingCore.FormatMillimetres(options.OutsideOffsetMm) + " мм"
                     + " (для стены — ещё половина её толщины).");
        messages.Add("Контур отодвинут внутрь витража на " + CutoffFramingCore.FormatMillimetres(options.InsideOffsetMm)
                     + " мм: нижняя линия поднята над низом, верхняя опущена под верх, чтобы отсечки соседних "
                     + "по высоте витражей с общей гранью не вставали друг в друга.");
        messages.Add("Внутренняя и внешняя отсечки не исключают друг друга: совпадения не проверяются, "
                     + "рядом с внутренней отсечкой внешняя остаётся.");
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
