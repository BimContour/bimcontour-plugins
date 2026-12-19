using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.ElementArea.Localization;
using BimContour.Revit.ElementArea.Models;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementArea.Services;

/// <summary>
///     The result of a write run: a run-level problem that stopped the run, or nothing when the run
///     completed (the per-row outcomes are then in the rows' <see cref="AreaRowStatus" /> values). The
///     detail is the API message of an unexpected failure; the UI appends it to the summary.
/// </summary>
public sealed class AreaWriteResult
{
    /// <summary>Creates the result.</summary>
    /// <param name="issue">The run-level problem, or <see cref="AreaWriteIssue.None" />.</param>
    /// <param name="detail">The API detail of the failure, or <see langword="null" />.</param>
    public AreaWriteResult(AreaWriteIssue issue, string? detail = null)
    {
        Issue = issue;
        Detail = detail;
    }

    /// <summary>The run-level problem, or <see cref="AreaWriteIssue.None" />.</summary>
    public AreaWriteIssue Issue { get; }

    /// <summary>The API detail of an unexpected failure, or <see langword="null" />.</summary>
    public string? Detail { get; }

    /// <summary>Whether the run completed and the rows hold the final statuses.</summary>
    public bool IsSuccess => Issue == AreaWriteIssue.None;
}

/// <summary>
///     The write half of the service: checkout of the worksets, creation of the missing project
///     parameter and the single named transaction that writes the areas.
/// </summary>
public sealed partial class CladdingAreaService
{
    /// <summary>The name of the write transaction — the single undo step of the run.</summary>
    public const string WriteTransactionName = "ElementArea: запись площади";

    /// <summary>
    ///     Writes the calculated areas of <paramref name="rows" /> into the parameter. The worksets are
    ///     checked out before the transactions start; a missing project parameter is created and bound
    ///     to the categories of the counted elements first; the values are written in one named
    ///     transaction. The rows are updated in place — the caller re-reads their statuses for the
    ///     summary.
    /// </summary>
    /// <param name="document">The document to write to.</param>
    /// <param name="settings">The run settings: the parameter name and the creation flag.</param>
    /// <param name="rows">The calculated rows; only the rows that still need a write are processed.</param>
    /// <param name="progress">Optional progress sink for the progress window.</param>
    public AreaWriteResult Write(
        Document document,
        AreaSettings settings,
        IReadOnlyList<AreaRow> rows,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (rows is null) throw new ArgumentNullException(nameof(rows));

        var parameterName = settings.EffectiveParameterName;
        var rowsToWrite = rows.Where(row => row.NeedsWrite).ToList();
        if (rowsToWrite.Count == 0) return new AreaWriteResult(AreaWriteIssue.None);

        // Элементы разрешаются один раз: запись использует те же экземпляры для проверки рабочих
        // наборов и для записи значений.
        var elements = new Dictionary<AreaRow, Element>();
        foreach (var row in rowsToWrite)
        {
            var element = FindElement(document, row.ElementId);
            if (element is null)
            {
                row.Status = AreaRowStatus.WriteError;
                continue;
            }

            elements[row] = element;
        }

        if (elements.Count == 0) return new AreaWriteResult(AreaWriteIssue.None);

        // Рабочие наборы должны быть выкуплены до открытия транзакции: CheckoutWorksets бросает,
        // пока транзакция открыта.
        if (!EnsureWorksetsEditable(document, elements.Values.ToList(), out var worksetDetail))
            return new AreaWriteResult(AreaWriteIssue.WorksetCheckoutFailed, worksetDetail);

        foreach (var row in rowsToWrite)
        {
            if (!elements.TryGetValue(row, out var element)) continue;
            if (!IsWorksetEditable(document, element)) row.Status = AreaRowStatus.WorksetNotEditable;
        }

        rowsToWrite = rowsToWrite.Where(row => row.NeedsWrite).ToList();
        if (rowsToWrite.Count == 0) return new AreaWriteResult(AreaWriteIssue.None);

        if (settings.CreateProjectParameter && rowsToWrite.Any(row => !row.ParameterFound))
        {
            var categories = CollectCategories(elements.Values);
            if (!EnsureProjectParameter(document, settings, categories, out var parameterIssue, out var parameterDetail))
                return new AreaWriteResult(parameterIssue, parameterDetail);
        }

        var total = rowsToWrite.Count;
        using var transaction = new Transaction(document, WriteTransactionName);
        transaction.Start();

        try
        {
            for (var index = 0; index < rowsToWrite.Count; index++)
            {
                var row = rowsToWrite[index];
                WriteRow(elements[row], row, parameterName);
                Report(progress, ElementAreaText.ElementsProgressFormatText, index + 1, total);
            }

            // Цикл записи закончен: фиксация — последняя фаза, и здесь Revit может показать диалог
            // предупреждения — индикатор не должен стоять на 100%, делая вид, что работа завершена.
            progress?.Invoke(new ProgressReport(ElementAreaText.CommittingProgressText, total, total));
            transaction.Commit();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ElementArea: не удалось записать площадь.");
            Rollback(transaction);
            foreach (var row in rowsToWrite)
            {
                if (row.Status == AreaRowStatus.Written) row.Status = AreaRowStatus.WriteError;
            }

            return new AreaWriteResult(AreaWriteIssue.None, exception.Message);
        }

        if (transaction.GetStatus() != TransactionStatus.Committed)
        {
            // Revit разрешил ошибку откатом вместо исключения: записи, успевшие сообщить об успехе,
            // не сохранились и становятся ошибками.
            _logger.LogWarning("ElementArea: транзакция записи площади откачена Revit.");
            foreach (var row in rowsToWrite)
            {
                if (row.Status == AreaRowStatus.Written) row.Status = AreaRowStatus.WriteError;
            }
        }

        _logger.LogInformation(
            "ElementArea: запись площади завершена — записано: {Written}, без изменений: {Unchanged}, ошибок: {Errors}, без площади: {NoArea}, без параметра: {NoParameter}, только чтение: {ReadOnly}, не выкуплено: {Workset}.",
            rows.Count(row => row.Status == AreaRowStatus.Written),
            rows.Count(row => row.Status == AreaRowStatus.Unchanged),
            rows.Count(row => row.Status == AreaRowStatus.WriteError),
            rows.Count(row => row.Status == AreaRowStatus.NoArea),
            rows.Count(row => row.Status == AreaRowStatus.NoParameter),
            rows.Count(row => row.Status == AreaRowStatus.ReadOnly),
            rows.Count(row => row.Status == AreaRowStatus.WorksetNotEditable));

        return new AreaWriteResult(AreaWriteIssue.None);
    }

    /// <summary>
    ///     Writes one row. The parameter is looked up again: it may have been created and bound since
    ///     the calculation, and the element value may have changed since then — both are handled by the
    ///     same no-change check that the calculation used.
    /// </summary>
    private static void WriteRow(Element element, AreaRow row, string parameterName)
    {
        var parameter = FindParameter(element, parameterName);
        if (parameter is null)
        {
            row.Status = AreaRowStatus.NoParameter;
            return;
        }

        if (!IsAreaParameter(parameter))
        {
            row.Status = AreaRowStatus.WrongParameterType;
            return;
        }

        if (parameter.IsReadOnly)
        {
            row.Status = AreaRowStatus.ReadOnly;
            return;
        }

        var oldValue = ReadParameterArea(parameter);
        if (!AreaFormat.NeedsWrite(oldValue, row.AreaSquareMeters))
        {
            row.Status = AreaRowStatus.Unchanged;
            return;
        }

        try
        {
            var internalValue = UnitUtils.ConvertToInternalUnits(row.AreaSquareMeters, UnitTypeId.SquareMeters);
            if (!parameter.Set(internalValue))
            {
                row.Status = AreaRowStatus.WriteError;
                return;
            }
        }
        catch (Exception)
        {
            row.Status = AreaRowStatus.WriteError;
            return;
        }

        row.Status = AreaRowStatus.Written;
        row.OldValueSquareMeters = row.AreaSquareMeters;
    }

    /// <summary>
    ///     The unique categories of the counted elements — the categories the created project parameter
    ///     is bound to. Categories that cannot be resolved are left out.
    /// </summary>
    private static IReadOnlyList<Category> CollectCategories(IEnumerable<Element> elements)
    {
        var categories = new List<Category>();
        var seen = new HashSet<ElementId>();
        foreach (var element in elements)
        {
            try
            {
                var category = element.Category;
                if (category is null || !seen.Add(category.Id)) continue;

                categories.Add(category);
            }
            catch (Exception)
            {
                // Нечитаемая категория элемента не участвует в привязке.
            }
        }

        return categories;
    }

    /// <summary>
    ///     Checks out the worksets of the elements that are not owned by the current user. Returns
    ///     <see langword="false" /> when the checkout itself failed: the write must not start then. A
    ///     non-workshared or detached document needs no checkout.
    /// </summary>
    private bool EnsureWorksetsEditable(Document document, IReadOnlyList<Element> elements, out string? detail)
    {
        detail = null;

        if (!document.IsWorkshared || document.IsDetached) return true;

        var worksetTable = document.GetWorksetTable();
        var worksetsToCheckout = new HashSet<WorksetId>();
        foreach (var element in elements)
        {
            var worksetId = ReadWorksetId(element);
            if (worksetId == WorksetId.InvalidWorksetId) continue;

            try
            {
                var workset = worksetTable.GetWorkset(worksetId);
                if (workset is null || workset.IsEditable) continue;
            }
            catch (Exception)
            {
                // Нечитаемый рабочий набор остаётся на проверку строки, которая пометит строку.
                continue;
            }

            worksetsToCheckout.Add(worksetId);
        }

        if (worksetsToCheckout.Count == 0) return true;

        try
        {
            var checkedOut = WorksharingUtils.CheckoutWorksets(document, worksetsToCheckout.ToList());
            _logger.LogInformation(
                "ElementArea: выкуплено рабочих наборов: {CheckedOut} из {Requested}.",
                checkedOut.Count,
                worksetsToCheckout.Count);
            return true;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementArea: не удалось выкупить рабочие наборы перед записью площади.");
            detail = exception.Message;
            return false;
        }
    }

    /// <summary>
    ///     Whether the element's workset is owned by the current user. Always true in a document that is
    ///     not workshared.
    /// </summary>
    private static bool IsWorksetEditable(Document document, Element element)
    {
        if (!document.IsWorkshared || document.IsDetached) return true;

        var worksetId = ReadWorksetId(element);
        if (worksetId == WorksetId.InvalidWorksetId) return true;

        try
        {
            var workset = document.GetWorksetTable().GetWorkset(worksetId);
            return workset is null || workset.IsEditable;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The element's workset id, or <see cref="WorksetId.InvalidWorksetId" /> when it is not readable.</summary>
    private static WorksetId ReadWorksetId(Element element)
    {
        try
        {
            return element.WorksetId ?? WorksetId.InvalidWorksetId;
        }
        catch (Exception)
        {
            return WorksetId.InvalidWorksetId;
        }
    }

    /// <summary>The element by id; <see langword="null" /> when it was deleted or the id is not resolvable.</summary>
    private static Element? FindElement(Document document, long elementId)
    {
        if (elementId <= 0) return null;

        try
        {
            return elementId.ToElementId().ToElement<Element>(document);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Rolls the transaction back when it is still open, ignoring a Revit-side failure.</summary>
    private static void Rollback(Transaction transaction)
    {
        try
        {
            if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
        }
        catch (Exception)
        {
            // Транзакция может быть уже закрыта Revit; ошибку сообщает вызывающий код.
        }
    }
}
