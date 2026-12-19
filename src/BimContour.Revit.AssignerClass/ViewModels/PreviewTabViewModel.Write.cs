using Autodesk.Revit.UI;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The write step of the «Предпросмотр» tab: applies the plan on the Revit thread in one
///     transaction, mirrors the actual per-row statuses back into the table and asks whether to save
///     the document. The guard refuses to write when the snapshot belongs to another document:
///     element ids are document-local.
/// </summary>
public sealed partial class PreviewTabViewModel
{
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private void Write()
    {
        if (_planApplied)
        {
            SetStatus("План уже записан — запустите назначение заново.", StatusMessageType.Error);
            return;
        }

        var plan = BuildSelectedPlan();
        if (plan is null) return;

        var uiApplication = _uiApplication;
        if (uiApplication?.ActiveUIDocument is null)
        {
            SetStatus("Откройте документ, чтобы записать коды.", StatusMessageType.Error);
            return;
        }

        var documentKey = SourceDocumentKey;
        if (documentKey is null || !string.Equals(documentKey, ActiveDocumentKey, StringComparison.Ordinal))
        {
            SetStatus("Снимок собран в другом документе — соберите элементы заново.", StatusMessageType.Error);
            return;
        }

        // The run captured the parameter it classified; editing the setting after the run must
        // not redirect the approved plan to another parameter.
        var parameterName = Result?.ParameterName ?? string.Empty;
        IsWriting = true;
        SetStatus("Запись кодов…", StatusMessageType.Info);

        // Shown before the request is queued: the wait for the Revit thread is part of the operation.
        _progress.Show("Запись кодов", uiApplication.MainWindowHandle);

        _revit.Post(() => WriteOnRevitThread(uiApplication, plan, documentKey, parameterName));
    }

    /// <summary>
    ///     Builds the write plan from the checked preview rows alone. The rows are types, so each
    ///     selected row is expanded onto its instances: a type write changes the type itself, while a
    ///     type duplicate has to reassign every instance of the type, exactly as a per-element plan did.
    ///     Unchecking a type excludes all of its instances, not merely its row. Returns
    ///     <see langword="null" /> and shows the reason when there is nothing to write.
    /// </summary>
    private WritePlan? BuildSelectedPlan()
    {
        var selected = AllRows.Where(row => row.IsSelected).ToList();
        if (selected.Count == 0)
        {
            SetStatus("Нечего записывать.", StatusMessageType.Error);
            return null;
        }

        var pairs = new List<(ElementDescriptor Descriptor, string? Code)>();
        foreach (var row in selected)
        {
            foreach (var instance in row.Instances)
                pairs.Add((instance, row.PlanRow.NewCode));
        }

        var plan = WritePlanner.Build(pairs, _settings.Load().OverwriteTypeCodes);

        if (plan.TypeWrites.Count == 0 && plan.TypeDuplicates.Count == 0)
        {
            SetStatus("Нечего записывать.", StatusMessageType.Error);
            return null;
        }

        return plan;
    }

    private bool CanWrite() => !IsWriting;

    private void WriteOnRevitThread(
        UIApplication uiApplication,
        WritePlan plan,
        string documentKey,
        string parameterName)
    {
        try
        {
            var document = uiApplication.ActiveUIDocument?.Document;
            if (document is null)
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => FinishWithError("Откройте документ, чтобы записать коды."));
                return;
            }

            // The active document may have changed while the request waited for the Revit thread.
            if (!string.Equals(DocumentKey(document), documentKey, StringComparison.Ordinal))
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() =>
                    FinishWithError("Снимок собран в другом документе — соберите элементы заново."));
                return;
            }

            var outcome = ApplyWithProgress(document, plan, parameterName);
            var saved = PromptSave(document, outcome);

            _dispatcher.InvokeIfNeeded(() => CompleteWrite(outcome, saved));
        }
        catch (Exception exception)
        {
            _progress.Close();
            _logger.LogError(exception, "AssignerClass: не удалось записать коды в модель.");
            _dispatcher.InvokeIfNeeded(() => FinishWithError($"Не удалось записать коды: {exception.Message}"));
            _notification.Error($"Не удалось записать коды: {exception.Message}");
        }
    }

    /// <summary>
    ///     Applies the plan with the progress window reporting. The window is closed before the save
    ///     prompt: a modal dialog must not sit under an always-on-top progress window.
    /// </summary>
    private ApplyResult ApplyWithProgress(Document document, WritePlan plan, string parameterName)
    {
        try
        {
            return _codeWriter.Apply(document, plan, parameterName, _progress.Report);
        }
        finally
        {
            _progress.Close();
        }
    }

    private void CompleteWrite(ApplyResult outcome, bool? saved)
    {
        _planApplied = true;
        ApplyOutcomes(outcome);
        SetStatus(
            WriteSummary(outcome, saved),
            FailedCount(outcome) > 0 ? StatusMessageType.Error : StatusMessageType.Info);
        IsWriting = false;
        WriteCompleted?.Invoke();
    }

    private void FinishWithError(string message)
    {
        IsWriting = false;
        SetStatus(message, StatusMessageType.Error);
    }

    /// <summary>
    ///     Projects the per-instance write outcome back onto the type rows: a row is failed when any of
    ///     its instances failed (with that reason), otherwise it takes the shared status. The writer
    ///     records one outcome per instance of the expanded plan.
    /// </summary>
    private void ApplyOutcomes(ApplyResult outcome)
    {
        var byElementId = new Dictionary<long, (WriteStatus Status, string? Reason)>();
        foreach (var row in outcome.RowOutcomes)
            byElementId[row.ElementId] = (row.Status, row.Reason);

        foreach (var row in AllRows)
        {
            WriteStatus? status = null;
            string? reason = null;
            var failed = false;

            foreach (var instance in row.Instances)
            {
                if (!byElementId.TryGetValue(instance.ElementId, out var item)) continue;

                if (item.Status == WriteStatus.Failed)
                {
                    status = WriteStatus.Failed;
                    reason = item.Reason;
                    failed = true;
                    break;
                }

                status ??= item.Status;
            }

            if (status is null) continue;

            row.ApplyOutcome(failed ? WriteStatus.Failed : status.Value, reason);
        }
    }

    /// <summary>
    ///     Asks to save the document when something actually reached the model. The prompt runs on
    ///     the Revit thread; a refused or failed save leaves the changes in the document until
    ///     Revit's own save.
    /// </summary>
    private bool? PromptSave(Document document, ApplyResult outcome)
    {
        if (outcome.TypesWritten == 0 && outcome.TypesDuplicated == 0) return null;

        if (!_inputPrompt.Confirm("Коды записаны в модель. Сохранить документ?", "Назначение кодов"))
            return false;

        try
        {
            // Save throws for a read-only file or a never-saved document; the caller reports the
            // failure without the write itself being lost.
            document.Save();
            return true;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "AssignerClass: не удалось сохранить документ после записи кодов.");
            return false;
        }
    }

    private static int FailedCount(ApplyResult outcome) =>
        outcome.RowOutcomes.Count(row => row.Status == WriteStatus.Failed);

    private static string PreviewSummary(AssignApplySummary summary, AssignmentRunResult result)
    {
        var text =
            $"Предпросмотр готов: в типы {summary.TypesWritten}, дублей типов {summary.TypesDuplicated}, " +
            $"без изменений {summary.UnchangedCount}, нет назначения {summary.NoAssignmentCount}; " +
            $"элементов всего {summary.Elements}.";

        if (result.SkippedCount > 0) text += $" Пропущено: {result.SkippedCount}.";

        return text;
    }

    private static string WriteSummary(ApplyResult outcome, bool? saved)
    {
        var written = outcome.RowOutcomes.Count(row => row.Status == WriteStatus.WrittenToType);
        var duplicated = outcome.RowOutcomes.Count(row => row.Status == WriteStatus.DuplicatedType);
        var unchanged = outcome.RowOutcomes.Count(row => row.Status == WriteStatus.Unchanged);
        var noAssignment = outcome.RowOutcomes.Count(row => row.Status == WriteStatus.NoAssignment);
        var failed = FailedCount(outcome);

        var text =
            $"Записано: в типы {outcome.TypesWritten}, дублей типов {outcome.TypesDuplicated}, " +
            $"элементов {written + duplicated}, без изменений {unchanged}, нет назначения {noAssignment}" +
            (failed > 0 ? $", ошибок {failed}." : ".");

        if (saved == true) text += " Документ сохранён.";
        else if (saved == false) text += " Документ не сохранён.";

        return text;
    }
}
