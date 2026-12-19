using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Cutoff.Models;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>
///     Команды шагов 1–3 вкладки «Главное»: проверка высот (аудит), подъём высоты до низа перекрытия и
///     создание 3D-объёмов помещений. Revit-чтение и запись идут на Revit-потоке через
///     <c>RevitTaskExecutor</c>, прогресс показывает <c>ProgressWindowService</c>, результат —
///     общая таблица «Результаты».
/// </summary>
public sealed partial class MainTabViewModel
{
    private const string HeightAuditOperation = "Проверить высоты";
    private const string HeightApplyOperation = "Поднять высоту";
    private const string VolumeOperation = "Создать 3D-объёмы";

    /// <summary>Проверяет высоты помещений без записи в модель и показывает строки в «Результатах».</summary>
    [RelayCommand]
    private void CheckHeights()
    {
        var uiApplication = _uiApplication;
        if (IsBusy) return;
        if (!HasActiveDocument(uiApplication)) return;

        var settings = LoadSettings();
        var options = new RoomHeightOptions
        {
            UndersideToleranceMm = settings.RoomUndersideToleranceMm,
            AboveGroundOnly = settings.RoomAboveGroundOnly,
            LevelIds = LevelSelection.SelectedLevelIds
        };

        RunHeights(uiApplication!, options, apply: false);
    }

    /// <summary>Поднимает высоту помещений до фактического низа перекрытия (с записью в модель).</summary>
    [RelayCommand]
    private void RaiseHeights()
    {
        var uiApplication = _uiApplication;
        if (IsBusy) return;
        if (!HasActiveDocument(uiApplication)) return;

        var settings = LoadSettings();
        var options = new RoomHeightOptions
        {
            UndersideToleranceMm = settings.RoomUndersideToleranceMm,
            AboveGroundOnly = settings.RoomAboveGroundOnly,
            LevelIds = LevelSelection.SelectedLevelIds
        };

        RunHeights(uiApplication!, options, apply: true);
    }

    /// <summary>Создаёт 3D-объёмы помещений в рабочем наборе «Demo_RoomVolumes» (с записью в модель).</summary>
    [RelayCommand]
    private void CreateVolumes()
    {
        var uiApplication = _uiApplication;
        if (IsBusy) return;
        if (!HasActiveDocument(uiApplication)) return;

        var settings = LoadSettings();
        var options = new RoomVolumeOptions
        {
            LevelIds = LevelSelection.SelectedLevelIds,
            AboveGroundOnly = settings.RoomAboveGroundOnly,
            WorksetName = settings.RoomVolumesWorksetName,
            EnableWorksharingIfNeeded = settings.EnableWorksharingIfNeeded,
            ReplaceExisting = settings.RoomReplaceVolumes
        };

        var documentKey = _documentKey;
        var ownerHandle = uiApplication!.MainWindowHandle;

        IsBusy = true;
        SetStatus("Создание 3D-объёмов помещений…", StatusMessageType.Info);

        _revit.Post(() =>
        {
            try
            {
                if (!TryGetRunDocument(uiApplication, documentKey, out var document)) return;

                try
                {
                    _progress.Show("Создание 3D-объёмов помещений", ownerHandle);

                    var result = _roomVolumes.Create(document, options, _progress.Report);
                    var rows = BuildVolumeRows(result.Rows);
                    var summary = SummarizeVolumes(result);

                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        _results.ShowRows(rows, summary, documentKey);
                        _results.Attach(uiApplication);
                        SetStatus(WithWorksetMessages(summary, result.WorksetMessages), HasVolumeProblems(result)
                            ? StatusMessageType.Error
                            : StatusMessageType.Info);
                        IsBusy = false;
                        RunCompleted?.Invoke();
                    });
                }
                finally
                {
                    _progress.Close();
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Cutoff: не удалось создать 3D-объёмы помещений.");
                _dispatcher.InvokeIfNeeded(() =>
                {
                    IsBusy = false;
                    SetStatus("Не удалось создать 3D-объёмы: " + exception.Message, StatusMessageType.Error);
                });
            }
        });
    }

    private void RunHeights(UIApplication uiApplication, RoomHeightOptions options, bool apply)
    {
        var documentKey = _documentKey;
        var ownerHandle = uiApplication.MainWindowHandle;

        IsBusy = true;
        SetStatus(apply ? "Подъём высоты помещений…" : "Проверка высот помещений…", StatusMessageType.Info);

        _revit.Post(() =>
        {
            try
            {
                if (!TryGetRunDocument(uiApplication, documentKey, out var document)) return;

                try
                {
                    _progress.Show(apply ? "Подъём высоты помещений" : "Проверка высот помещений", ownerHandle);
                    if (apply)
                    {
                        var result = _roomHeights.Apply(document, options, _progress.Report);
                        var rows = BuildHeightRows(result.Rows, apply: true);
                        var summary = SummarizeHeightApply(result);
                        _dispatcher.InvokeIfNeeded(() =>
                        {
                            _results.ShowRows(rows, summary, documentKey);
                            _results.Attach(uiApplication);
                            SetStatus(summary, HasHeightProblems(result) ? StatusMessageType.Error : StatusMessageType.Info);
                            IsBusy = false;
                            RunCompleted?.Invoke();
                        });
                    }
                    else
                    {
                        var result = _roomHeights.Audit(document, options, _progress.Report);
                        var rows = BuildHeightRows(result.Rows, apply: false);
                        var summary = SummarizeHeightAudit(result);
                        _dispatcher.InvokeIfNeeded(() =>
                        {
                            _results.ShowRows(rows, summary, documentKey);
                            _results.Attach(uiApplication);
                            SetStatus(summary, StatusMessageType.Info);
                            IsBusy = false;

                            // Окно переключается на «Результаты» после любой завершённой без
                            // исключения операции, включая аудит: пользователь пришёл за таблицей.
                            RunCompleted?.Invoke();
                        });
                    }
                }
                finally
                {
                    _progress.Close();
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Cutoff: не удалось выполнить операцию с высотами помещений.");
                _dispatcher.InvokeIfNeeded(() =>
                {
                    IsBusy = false;
                    SetStatus("Не удалось выполнить операцию: " + exception.Message, StatusMessageType.Error);
                });
            }
        });
    }

    /// <summary>
    ///     Команда без активного документа не выходит молча: в статусе объясняется, что нужно
    ///     открыть модель и повторить операцию.
    /// </summary>
    private bool HasActiveDocument(UIApplication? uiApplication)
    {
        if (uiApplication?.ActiveUIDocument?.Document is not null) return true;

        SetStatus("Нет активного документа Revit — откройте модель и повторите операцию.",
            StatusMessageType.Error);
        return false;
    }

    /// <summary>
    ///     Документ на Revit-потоке должен быть тем, к которому привязана вкладка: пользователь мог
    ///     переключить документ, пока окно оставалось открытым.
    /// </summary>
    private bool TryGetRunDocument(UIApplication uiApplication, string? expectedKey, out Document document)
    {
        document = null!;
        var active = uiApplication.ActiveUIDocument?.Document;
        if (active is null || expectedKey is null
            || !string.Equals(DocumentIdentity.Key(active), expectedKey, StringComparison.Ordinal))
        {
            _dispatcher.InvokeIfNeeded(() =>
            {
                IsBusy = false;
                SetStatus("Документ изменился — откройте окно плагина заново и повторите операцию.",
                    StatusMessageType.Error);
            });
            return false;
        }

        document = active;
        return true;
    }

    private static IReadOnlyList<ResultRowViewModel> BuildHeightRows(
        IReadOnlyList<RoomHeightRow> rows,
        bool apply)
    {
        var result = new List<ResultRowViewModel>(rows.Count);
        foreach (var row in rows)
        {
            result.Add(new ResultRowViewModel(
                operation: apply ? HeightApplyOperation : HeightAuditOperation,
                level: row.LevelName,
                kind: HeightKind(row.Status, apply),
                status: HeightStatusText(row.Status, apply),
                elementId: row.RoomId,
                count: row.Hits,
                message: row.Message));
        }

        return result;
    }

    private static IReadOnlyList<ResultRowViewModel> BuildVolumeRows(IReadOnlyList<RoomVolumeRow> rows)
    {
        var result = new List<ResultRowViewModel>(rows.Count);
        foreach (var row in rows)
        {
            result.Add(new ResultRowViewModel(
                operation: VolumeOperation,
                level: row.LevelName,
                kind: VolumeKind(row.Outcome),
                status: VolumeStatusText(row.Outcome),
                elementId: row.DirectShapeId > 0 ? row.DirectShapeId : row.RoomId,
                count: row.Solids,
                message: VolumeMessage(row)));
        }

        return result;
    }

    private static ResultRowKind HeightKind(RoomHeightStatus status, bool apply) => status switch
    {
        RoomHeightStatus.AlreadyCorrect => ResultRowKind.Success,
        RoomHeightStatus.Ready => apply ? ResultRowKind.Error : ResultRowKind.Warning,
        RoomHeightStatus.NoOverheadFloor => ResultRowKind.Warning,
        RoomHeightStatus.VariableUnderside => ResultRowKind.Warning,
        RoomHeightStatus.Unplaced => ResultRowKind.Skipped,
        RoomHeightStatus.NoUpperLevel => ResultRowKind.Error,
        _ => ResultRowKind.Info
    };

    private static string HeightStatusText(RoomHeightStatus status, bool apply) => status switch
    {
        RoomHeightStatus.AlreadyCorrect => "Уже верно",
        RoomHeightStatus.Ready => apply ? "Не поднято" : "Можно поднять",
        RoomHeightStatus.NoOverheadFloor => "Нет перекрытия",
        RoomHeightStatus.VariableUnderside => "Переменный низ",
        RoomHeightStatus.Unplaced => "Не размещено",
        RoomHeightStatus.NoUpperLevel => "Нет уровня",
        _ => string.Empty
    };

    private static ResultRowKind VolumeKind(RoomVolumeOutcome outcome) => outcome switch
    {
        RoomVolumeOutcome.Created => ResultRowKind.Success,
        RoomVolumeOutcome.SkippedExisting => ResultRowKind.Skipped,
        RoomVolumeOutcome.Failed => ResultRowKind.Error,
        RoomVolumeOutcome.ValidationWarning => ResultRowKind.Warning,
        _ => ResultRowKind.Info
    };

    private static string VolumeStatusText(RoomVolumeOutcome outcome) => outcome switch
    {
        RoomVolumeOutcome.Ready => "Геометрия готова",
        RoomVolumeOutcome.Created => "Создан",
        RoomVolumeOutcome.SkippedExisting => "Уже есть",
        RoomVolumeOutcome.Failed => "Ошибка",
        RoomVolumeOutcome.ValidationWarning => "Замечание",
        _ => string.Empty
    };

    private static string VolumeMessage(RoomVolumeRow row)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(row.Method)) parts.Add("способ: " + row.Method);
        if (row.VolumeM3 > 0) parts.Add("объём: " + row.VolumeM3.ToString("0.###") + " м³");
        if (!string.IsNullOrEmpty(row.Error)) parts.Add(row.Error);
        else if (row.Outcome == RoomVolumeOutcome.Created) parts.Add("объём помещения создан плагином.");
        return string.Join("; ", parts);
    }

    private static string SummarizeHeightAudit(RoomHeightAuditResult result)
    {
        var summary = "Помещений: " + result.RoomsTotal
                      + "; можно поднять: " + result.ReadyCount
                      + "; уже верно: " + CountOf(result.ByStatus, RoomHeightStatus.AlreadyCorrect)
                      + "; ручная проверка: "
                      + (CountOf(result.ByStatus, RoomHeightStatus.NoOverheadFloor)
                         + CountOf(result.ByStatus, RoomHeightStatus.VariableUnderside));
        var unplaced = CountOf(result.ByStatus, RoomHeightStatus.Unplaced);
        if (unplaced > 0) summary += "; не размещено: " + unplaced;
        return WithUndergroundSkip(summary + ".", result.ExcludedUnderground);
    }

    private static string SummarizeHeightApply(RoomHeightApplyResult result)
    {
        var rows = result.Rows;
        var problems = rows.Where(row => row.Status is RoomHeightStatus.Ready or RoomHeightStatus.NoUpperLevel).Count();
        var summary = "Помещений: " + rows.Count
                      + "; поднято: " + result.Changed
                      + "; уже верно: " + result.AlreadyCorrect
                      + "; ручная проверка: " + result.ManualReview;
        if (problems > 0) summary += "; ошибок: " + problems;
        if (result.ExcludedUnplaced > 0) summary += "; не размещено: " + result.ExcludedUnplaced;
        return WithUndergroundSkip(summary + ".", result.ExcludedUnderground);
    }

    private static string SummarizeVolumes(RoomVolumeCreateResult result)
    {
        var rows = result.Rows;
        var created = rows.Where(row => row.Outcome == RoomVolumeOutcome.Created).Count();
        var skipped = rows.Where(row => row.Outcome == RoomVolumeOutcome.SkippedExisting).Count();
        var failed = rows.Where(row => row.Outcome == RoomVolumeOutcome.Failed).Count();
        var warned = rows.Where(row => row.Outcome == RoomVolumeOutcome.ValidationWarning).Count();

        var summary = "Помещений: " + result.Requested
                      + "; создано: " + created
                      + "; уже есть: " + skipped
                      + "; ошибок: " + failed;
        if (warned > 0) summary += "; замечаний проверки: " + warned;
        if (!string.IsNullOrEmpty(result.Notice)) summary += "; " + result.Notice;
        return WithUndergroundSkip(summary + ".", result.ExcludedUnderground);
    }

    /// <summary>
    ///     Дописывает в сводку счётчик помещений, пропущенных включённым фильтром «только надземные»:
    ///     по умолчанию фильтр выключен (как в источнике), и пропуск подземных этажей не должен быть
    ///     молчаливым.
    /// </summary>
    private static string WithUndergroundSkip(string summary, int excludedUnderground)
        => excludedUnderground <= 0
            ? summary
            : summary.TrimEnd('.') + "; пропущено подземных: " + excludedUnderground
              + " (настройка «только надземные»).";

    private static string WithWorksetMessages(string summary, IReadOnlyList<string> worksetMessages)
        => worksetMessages.Count == 0 ? summary : summary + " " + string.Join(" ", worksetMessages);

    private static bool HasHeightProblems(RoomHeightApplyResult result)
        => result.Rows.Any(row => row.Status is RoomHeightStatus.Ready or RoomHeightStatus.NoUpperLevel);

    private static bool HasVolumeProblems(RoomVolumeCreateResult result)
        => result.Rows.Any(row => row.Outcome is RoomVolumeOutcome.Failed or RoomVolumeOutcome.ValidationWarning);

    private static int CountOf(IReadOnlyDictionary<RoomHeightStatus, int> byStatus, RoomHeightStatus status)
        => byStatus.TryGetValue(status, out var count) ? count : 0;
}
