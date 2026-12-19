using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Cutoff.Models;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>
///     Команды шагов 4–5 вкладки «Главное»: внутренняя отсечка по объёмам помещений и внешняя
///     отсечка по витражам. Обе операции пишутся в рабочий набор «Demo_Cutoffs».
/// </summary>
/// <remarks>
///     Этажи здесь не выбираются: единственная таблица уровней — шаг 3 на той же вкладке
///     (<see cref="LevelSelection" />), её выбор ограничивает все шаги. Revit-работа выполняется
///     на Revit-потоке через <see cref="RevitTaskExecutor" />, прогресс — <see cref="ProgressWindowService" />,
///     строки отчёта уходят в общую вкладку «Результаты». После завершённой операции поднимается
///     <see cref="RunCompleted" /> — окно переключается на «Результаты».
/// </remarks>
public sealed partial class MainTabViewModel
{
    /// <summary>Проверяет внутреннюю отсечку без записи в модель.</summary>
    [RelayCommand]
    private void AuditInternal() => RunInternal(build: false);

    /// <summary>Строит внутреннюю отсечку по этажам.</summary>
    [RelayCommand]
    private void BuildInternal() => RunInternal(build: true);

    /// <summary>Проверяет внешнюю отсечку без записи в модель.</summary>
    [RelayCommand]
    private void AuditExternal() => RunExternal(build: false);

    /// <summary>Строит внешнюю отсечку по фасаду связанной модели.</summary>
    [RelayCommand]
    private void BuildExternal() => RunExternal(build: true);

    /// <summary>Подставляет текущие настройки в подписи секций (источник истины — вкладка «Настройки»).</summary>
    private void ApplySettings()
    {
        var settings = LoadSettings();
        InternalSettingsText = DescribeInternal(CreateInternalOptions(settings));
        ExternalSettingsText = DescribeExternal(CreateExternalOptions(settings));
    }

    /// <summary>Собирает параметры внутренней отсечки из настроек и выбранных этажей.</summary>
    private InternalCutoffOptions CreateInternalOptions(AppSettings settings)
    {
        return new InternalCutoffOptions
        {
            LevelIds = LevelSelection.SelectedLevelIds,
            WallToleranceMm = settings.InternalWallToleranceMm,
            SupportToleranceMm = settings.InternalSupportToleranceMm,
            ReplaceExisting = settings.InternalReplaceExisting,
            DeduplicateInterstory = settings.InternalDeduplicateInterstory,
            ExcludeRoomNames = settings.InternalExcludeRoomNames,
            ExteriorFacadesOnly = settings.InternalExteriorFacadesOnly,
            ExcludeFacadeComments = string.IsNullOrWhiteSpace(settings.ExcludeFacadeComments)
                ? CutoffDefaults.ExcludedFacadeComment
                : settings.ExcludeFacadeComments.Trim(),
            HorizontalOnly = settings.InternalHorizontalOnly,
            WorksetName = string.IsNullOrWhiteSpace(settings.CutoffsWorksetName)
                ? CutoffDefaults.CutoffsWorksetName
                : settings.CutoffsWorksetName,
            EnableWorksharingIfNeeded = settings.EnableWorksharingIfNeeded
        };
    }

    /// <summary>Собирает параметры внешней отсечки из настроек и выбранных этажей.</summary>
    private ExternalCutoffOptions CreateExternalOptions(AppSettings settings)
    {
        return new ExternalCutoffOptions
        {
            FacadeLinkNameContains = settings.FacadeLinkNameContains?.Trim() ?? string.Empty,
            FacadeCode = string.IsNullOrWhiteSpace(settings.FacadeCode) ? CutoffDefaults.FacadeCode : settings.FacadeCode.Trim(),
            LevelIds = LevelSelection.SelectedLevelIds,
            ReplaceExisting = settings.ExternalReplaceExisting,
            OutsideOffsetMm = settings.ExternalOutsideOffsetMm,
            InsideOffsetMm = settings.ExternalInsideOffsetMm,
            ExcludeFacadeComments = string.IsNullOrWhiteSpace(settings.ExcludeFacadeComments)
                ? CutoffDefaults.ExcludedFacadeComment
                : settings.ExcludeFacadeComments.Trim(),
            WorksetName = string.IsNullOrWhiteSpace(settings.CutoffsWorksetName)
                ? CutoffDefaults.CutoffsWorksetName
                : settings.CutoffsWorksetName,
            EnableWorksharingIfNeeded = settings.EnableWorksharingIfNeeded
        };
    }

    /// <summary>Запускает проверку или построение внутренней отсечки на Revit-потоке.</summary>
    private void RunInternal(bool build)
    {
        if (IsBusy) return;

        var uiApplication = _uiApplication;
        var document = _document;
        var documentKey = _documentKey;
        if (uiApplication is null || document is null || documentKey is null)
        {
            SetStatus("Нет активного документа: откройте окно плагина на модели.", StatusMessageType.Error);
            return;
        }

        var settings = LoadSettings();
        var options = CreateInternalOptions(settings);
        InternalSettingsText = DescribeInternal(options);
        var title = build ? "Построение внутренней отсечки" : "Проверка внутренней отсечки";
        var ownerHandle = uiApplication.MainWindowHandle;
        var operation = "Внутренняя отсечка";

        IsBusy = true;
        SetStatus(build ? "Построение внутренней отсечки…" : "Поиск осей внутренней отсечки…", StatusMessageType.Info);

        _revit.Post(() =>
        {
            try
            {
                var activeDocument = uiApplication.ActiveUIDocument?.Document;
                if (!IsSameDocument(activeDocument, documentKey))
                {
                    FinishWithError(uiApplication, "Документ изменился: откройте окно плагина на нужной модели и повторите.");
                    return;
                }

                _progress.Show(title, ownerHandle);
                if (build)
                {
                    var result = _internalCutoffs.Build(activeDocument!, options, ReportProgress);
                    var rows = BuildResultRows(operation, result);
                    var summary = SummarizeInternalBuild(result);
                    var hasError = result.Floors.Any(floor => floor.Status == CutoffFloorStatus.Error);
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        ShowRows(uiApplication, rows, summary, documentKey);
                        IsBusy = false;
                        SetStatus(summary, hasError ? StatusMessageType.Error : StatusMessageType.Info);
                        RunCompleted?.Invoke();
                    });
                }
                else
                {
                    var result = _internalCutoffs.Audit(activeDocument!, options, ReportProgress);
                    var rows = AuditResultRows(operation, result);
                    var summary = SummarizeAudit(result);
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        ShowRows(uiApplication, rows, summary, documentKey);
                        IsBusy = false;
                        SetStatus(summary, StatusMessageType.Info);
                        RunCompleted?.Invoke();
                    });
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Cutoff: операция внутренней отсечки не удалась.");
                FinishWithError(uiApplication, exception.Message);
            }
            finally
            {
                _progress.Close();
            }
        });
    }

    /// <summary>Запускает проверку или построение внешней отсечки на Revit-потоке.</summary>
    private void RunExternal(bool build)
    {
        if (IsBusy) return;

        var uiApplication = _uiApplication;
        var document = _document;
        var documentKey = _documentKey;
        if (uiApplication is null || document is null || documentKey is null)
        {
            SetStatus("Нет активного документа: откройте окно плагина на модели.", StatusMessageType.Error);
            return;
        }

        var settings = LoadSettings();
        var options = CreateExternalOptions(settings);
        ExternalSettingsText = DescribeExternal(options);
        var title = build ? "Построение внешней отсечки" : "Проверка внешней отсечки";
        var ownerHandle = uiApplication.MainWindowHandle;
        var operation = "Внешняя отсечка";

        IsBusy = true;
        SetStatus(build ? "Построение внешней отсечки…" : "Поиск контура внешней отсечки…", StatusMessageType.Info);

        _revit.Post(() =>
        {
            try
            {
                var activeDocument = uiApplication.ActiveUIDocument?.Document;
                if (!IsSameDocument(activeDocument, documentKey))
                {
                    FinishWithError(uiApplication, "Документ изменился: откройте окно плагина на нужной модели и повторите.");
                    return;
                }

                _progress.Show(title, ownerHandle);
                if (build)
                {
                    var result = _externalCutoffs.Build(activeDocument!, options, ReportProgress);
                    var rows = BuildResultRows(operation, result);
                    var summary = SummarizeExternalBuild(result);
                    var hasError = result.Floors.Any(floor => floor.Status == CutoffFloorStatus.Error);
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        ShowRows(uiApplication, rows, summary, documentKey);
                        IsBusy = false;
                        SetStatus(summary, hasError ? StatusMessageType.Error : StatusMessageType.Info);
                        RunCompleted?.Invoke();
                    });
                }
                else
                {
                    var result = _externalCutoffs.Audit(activeDocument!, options, ReportProgress);
                    var rows = AuditResultRows(operation, result);
                    var summary = SummarizeAudit(result);
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        ShowRows(uiApplication, rows, summary, documentKey);
                        IsBusy = false;
                        SetStatus(summary, StatusMessageType.Info);
                        RunCompleted?.Invoke();
                    });
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Cutoff: операция внешней отсечки не удалась.");
                FinishWithError(uiApplication, exception.Message);
            }
            finally
            {
                _progress.Close();
            }
        });
    }

    /// <summary>Проверяет, что Revit всё ещё показывает тот же документ, на котором открыто окно.</summary>
    private static bool IsSameDocument(Document? document, string expectedKey)
        => document is not null && string.Equals(DocumentIdentity.Key(document), expectedKey, StringComparison.Ordinal);

    /// <summary>Показывает строки операции в общей вкладке «Результаты» и привязывает её к документу.</summary>
    private void ShowRows(UIApplication uiApplication, IReadOnlyList<ResultRowViewModel> rows, string summary, string documentKey)
    {
        _results.ShowRows(rows, summary, documentKey);
        _results.Attach(uiApplication);
    }

    /// <summary>Завершает операцию ошибкой: сбрасывает признак занятости и пишет причину в статус.</summary>
    private void FinishWithError(UIApplication uiApplication, string message)
    {
        _dispatcher.InvokeIfNeeded(() =>
        {
            IsBusy = false;
            SetStatus("Операция не выполнена: " + message, StatusMessageType.Error);
            _results.Attach(uiApplication);
        });
    }

    /// <summary>Проксирует отчёт сервиса в окно прогресса.</summary>
    private void ReportProgress(string message, int processed, int total) => _progress.Report(message, processed, total);

    /// <summary>Строки таблицы результатов по итогам проверки: один этаж — одна строка.</summary>
    private static List<ResultRowViewModel> AuditResultRows(string operation, CutoffAuditResult result)
    {
        var rows = new List<ResultRowViewModel>();
        foreach (var floor in result.Floors)
        {
            var found = floor.Segments > 0;
            var details = new List<string>();
            if (floor.SourceCount > 0) details.Add("источников: " + floor.SourceCount);
            if (floor.FacadeFaces > 0) details.Add("граней: " + floor.FacadeFaces);
            if (floor.ByKind.Count > 0) details.Add("виды: " + FormatCounts(floor.ByKind));
            if (floor.Excluded.Count > 0) details.Add("отброшено: " + FormatCounts(floor.Excluded));
            if (!string.IsNullOrEmpty(floor.LevelName)) details.Add("уровень: " + floor.LevelName);
            rows.Add(new ResultRowViewModel(operation, FloorCaption(floor.BottomZMm),
                found ? ResultRowKind.Success : ResultRowKind.Skipped,
                found ? "Найдено" : "Нет отрезков",
                count: floor.Segments, lengthMm: floor.LengthMm, message: string.Join("; ", details)));
        }

        AddMessageRows(rows, operation, result.Messages);
        return rows;
    }

    /// <summary>Строки таблицы результатов по итогам построения: один этаж — одна строка.</summary>
    private static List<ResultRowViewModel> BuildResultRows(string operation, CutoffBuildResult result)
    {
        var rows = new List<ResultRowViewModel>();
        foreach (var floor in result.Floors)
        {
            var details = new List<string> { "план: " + floor.Planned };
            if (floor.DeletedPrevious > 0) details.Add("удалено прежних: " + floor.DeletedPrevious);
            if (floor.OrientationFailures > 0) details.Add("не прошли ориентацию: " + floor.OrientationFailures);
            if (!string.IsNullOrEmpty(floor.Error)) details.Add(floor.Error);
            details.AddRange(floor.Messages);
            var firstId = floor.CreatedIds.Count > 0 ? floor.CreatedIds[0] : 0;
            rows.Add(new ResultRowViewModel(operation, FloorCaption(floor.BottomZMm), StatusKind(floor.Status),
                StatusText(floor.Status), elementId: firstId, count: floor.Created, lengthMm: floor.NativeLengthMm,
                message: string.Join("; ", details), elementIds: floor.CreatedIds));
        }

        AddMessageRows(rows, operation, result.Messages);
        return rows;
    }

    /// <summary>Добавляет примечания операции отдельными информационными строками.</summary>
    private static void AddMessageRows(List<ResultRowViewModel> rows, string operation, IReadOnlyList<string> messages)
    {
        foreach (var message in messages)
        {
            rows.Add(new ResultRowViewModel(operation, "—", ResultRowKind.Info, "Примечание", message: message));
        }
    }

    private static ResultRowKind StatusKind(CutoffFloorStatus status) => status switch
    {
        CutoffFloorStatus.Created => ResultRowKind.Success,
        CutoffFloorStatus.SkippedNoSegments => ResultRowKind.Skipped,
        _ => ResultRowKind.Error
    };

    private static string StatusText(CutoffFloorStatus status) => status switch
    {
        CutoffFloorStatus.Created => "Построено",
        CutoffFloorStatus.SkippedNoSegments => "Пропущен",
        _ => "Ошибка"
    };

    private static string FloorCaption(double bottomZMm)
        => "Отм. " + bottomZMm.ToString("0.#", CultureInfo.CurrentCulture) + " мм";

    private static string FormatCounts(IReadOnlyDictionary<string, int> counts)
        => string.Join(", ", counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key + " — " + pair.Value));

    /// <summary>Сводка проверки отсечки.</summary>
    private static string SummarizeAudit(CutoffAuditResult result)
    {
        var summary = string.Format(CultureInfo.CurrentCulture,
            "Этажей: {0}; отрезков: {1}; длина: {2:0.#} мм; предупреждений модели: {3}.",
            result.FloorCount, result.Segments.Count, result.TotalLengthMm, result.Warnings);
        if (result.FacadeFaces > 0) summary += " Граней фасада: " + result.FacadeFaces + ".";
        return summary;
    }

    /// <summary>Сводка построения внутренней отсечки.</summary>
    private static string SummarizeInternalBuild(CutoffBuildResult result)
    {
        var errors = result.Floors.Count(floor => floor.Status == CutoffFloorStatus.Error);
        var skipped = result.Floors.Count(floor => floor.Status == CutoffFloorStatus.SkippedNoSegments);
        return string.Format(CultureInfo.CurrentCulture,
            "Внутренняя отсечка: этажей {0}, создано {1} элементов, длина {2:0.##} м, пропущено этажей {3}, ошибок {4}; предупреждений модели: {5}.",
            result.Floors.Count, result.Elements, result.NativeLengthMm / 1000.0, skipped, errors, result.WarningsAfter);
    }

    /// <summary>Сводка построения внешней отсечки.</summary>
    private static string SummarizeExternalBuild(CutoffBuildResult result)
    {
        var errors = result.Floors.Count(floor => floor.Status == CutoffFloorStatus.Error);
        var skipped = result.Floors.Count(floor => floor.Status == CutoffFloorStatus.SkippedNoSegments);
        return string.Format(CultureInfo.CurrentCulture,
            "Внешняя отсечка: этажей {0}, создано {1} элементов, длина {2:0.##} м, пропущено этажей {3}, ошибок {4}; предупреждений модели: {5}.",
            result.Floors.Count, result.Elements, result.NativeLengthMm / 1000.0, skipped, errors, result.WarningsAfter);
    }

    /// <summary>Подпись параметров внутренней отсечки в окне (профиль фиксирован, как в источнике).</summary>
    private static string DescribeInternal(InternalCutoffOptions options)
    {
        return string.Format(CultureInfo.CurrentCulture,
            "Профиль {0:0.#}×{0:0.#} мм (фиксирован); допуск стен {1:0.#} мм; опора {2:0.#} мм; пересоздавать: {3}; исключаемые помещения: «{4}»; рабочий набор «{5}».",
            CutoffDefaults.InternalLegMm, options.WallToleranceMm, options.SupportToleranceMm,
            options.ReplaceExisting ? "да" : "нет",
            string.IsNullOrWhiteSpace(options.ExcludeRoomNames) ? "нет" : options.ExcludeRoomNames,
            options.WorksetName);
    }

    /// <summary>Подпись параметров внешней отсечки в окне (сечение фиксировано, как в источнике).</summary>
    private static string DescribeExternal(ExternalCutoffOptions options)
    {
        return string.Format(CultureInfo.CurrentCulture,
            "Контур витражей: сечение {0:0.#}×{0:0.#} мм (фиксировано), наружу {1:0.#} мм, внутрь {2:0.#} мм; связь: «{3}» (если витражей в связях нет — текущий документ); код фасада {4}; пересоздавать: {5}; рабочий набор «{6}».",
            CutoffDefaults.ExternalSectionMm,
            options.OutsideOffsetMm,
            options.InsideOffsetMm,
            string.IsNullOrWhiteSpace(options.FacadeLinkNameContains) ? "единственная подходящая" : options.FacadeLinkNameContains,
            string.IsNullOrWhiteSpace(options.FacadeCode) ? CutoffDefaults.FacadeCode : options.FacadeCode,
            options.ReplaceExisting ? "да" : "нет", options.WorksetName);
    }
}
