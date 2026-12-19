using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.RailingFlip.Localization;
using BimContour.Revit.RailingFlip.Models;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RailingFlip.Services;

/// <summary>
///     The Revit half of the module: reads the selected railings into table rows and turns their
///     trajectories by 180° in one named transaction. Must run on the Revit thread.
/// </summary>
/// <remarks>
///     <para>
///         The trajectory is the railing sketch path returned by <see cref="Railing.GetPath" />. The
///         run builds the same path in reverse — every curve is reversed and the curves are taken in
///         reverse order — and assigns it with <see cref="Railing.SetPath" />. That keeps the path
///         geometry in place while reversing its direction, so the top rail profile (for example the
///         flashing profile of a railing) turns to the other side. For a single straight segment this
///         is exactly a 180° turn of the sketch line around its midpoint (the «Повернуть» / Rotate
///         tool); for a path with corners the whole chain is reversed instead of every segment
///         separately, so the shape stays connected and in place.
///     </para>
///     <para>
///         This is deliberately not <see cref="Railing.Flip" />: that method only flips the railing's
///         handrail side and left the top rail profile of these ограждения-отливы untouched.
///     </para>
///     <para>
///         The run first checks out the worksets of the railings that are not owned by the current
///         user (outside the transaction — Revit rejects the checkout inside one), then reverses the
///         path of every eligible railing in a single transaction, so one Ctrl+Z undoes the whole run.
///         A railing whose path cannot be read or assigned is reported on its row and does not stop the
///         others.
///     </para>
/// </remarks>
public sealed class RailingFlipService
{
    private readonly ILogger<RailingFlipService> _logger;

    /// <summary>Creates the service.</summary>
    /// <param name="logger">Diagnostics sink.</param>
    public RailingFlipService(ILogger<RailingFlipService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Captures the railings from the given selection. Elements that are not railings are skipped
    ///     and counted in <see cref="RailingSelection.IgnoredElementCount" />; the rows are ordered by
    ///     element id so the table is stable between reads.
    /// </summary>
    /// <param name="document">The active document.</param>
    /// <param name="selectedIds">The element ids of the current model selection.</param>
    public RailingSelection ReadSelection(Document document, ICollection<ElementId> selectedIds)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (selectedIds is null) throw new ArgumentNullException(nameof(selectedIds));

        var rows = new List<RailingRow>();
        foreach (var elementId in selectedIds)
        {
            if (elementId is null) continue;

            Railing? railing;
            try
            {
                railing = document.GetElement(elementId) as Railing;
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "RailingFlip: не удалось прочитать выбранный элемент {Id}.", elementId);
                continue;
            }

            if (railing is not null) rows.Add(CreateRow(document, railing));
        }

        rows.Sort((left, right) => left.ElementId.CompareTo(right.ElementId));
        return new RailingSelection(rows, selectedIds.Count, DocumentIdentity.Key(document) ?? string.Empty);
    }

    /// <summary>
    ///     Reverses the trajectory of every railing row in one transaction. The rows are updated in
    ///     place with the per-row outcome; a document-level problem is returned as the result's
    ///     <see cref="RailingFlipResult.Issue" />.
    /// </summary>
    /// <param name="document">The document the rows were captured from.</param>
    /// <param name="rows">The railings to turn; the rows' elements are resolved by id again.</param>
    public RailingFlipResult ReverseTrajectories(Document document, IReadOnlyList<RailingRow> rows)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (rows is null) throw new ArgumentNullException(nameof(rows));

        if (document.IsReadOnly)
            return new RailingFlipResult(RailingFlipIssue.ReadOnlyDocument);

        // Document.IsModifiable is a dynamic state: outside an open transaction it reports false even
        // for a perfectly editable document, so it must never guard the run before Transaction.Start
        // (it would reject every turn). The permanent read-only file state is checked above; start
        // and modification failures surface from the guarded transaction below.

        var elements = new Dictionary<RailingRow, Railing>();
        foreach (var row in rows)
        {
            row.Status = RailingRowStatus.Pending;
            row.Detail = string.Empty;

            var railing = FindRailing(document, row.ElementId);
            if (railing is null)
            {
                row.Status = RailingRowStatus.NotFound;
                continue;
            }

            elements[row] = railing;
        }

        if (elements.Count == 0) return new RailingFlipResult(RailingFlipIssue.None);

        var checkoutError = TryCheckoutWorksets(document, elements.Values);
        var eligible = new List<KeyValuePair<RailingRow, Railing>>();
        foreach (var pair in elements)
        {
            if (!IsWorksetEditable(document, pair.Value))
            {
                pair.Key.Status = RailingRowStatus.WorksetNotEditable;
                pair.Key.Detail = checkoutError ?? string.Empty;
                continue;
            }

            eligible.Add(pair);
        }

        if (eligible.Count == 0) return new RailingFlipResult(RailingFlipIssue.None);

        using var transaction = new Transaction(document, RailingFlipConstants.FlipTransactionName);
        try
        {
            transaction.Start();

            foreach (var pair in eligible)
            {
                if (TryReversePath(pair.Value, out var error))
                {
                    pair.Key.Status = RailingRowStatus.Done;
                    continue;
                }

                pair.Key.Status = RailingRowStatus.Error;
                pair.Key.Detail = error;
                _logger.LogWarning(
                    "RailingFlip: не удалось развернуть траекторию ограждения {ElementId}: {Error}.",
                    pair.Key.ElementId,
                    error);
            }

            transaction.Commit();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "RailingFlip: транзакция разворота ограждений не выполнена.");
            Rollback(transaction);
            MarkNotCommitted(eligible);
            return new RailingFlipResult(RailingFlipIssue.TransactionFailed, exception.Message);
        }

        if (transaction.GetStatus() != TransactionStatus.Committed)
        {
            _logger.LogWarning("RailingFlip: Revit отменил транзакцию разворота ограждений.");
            MarkNotCommitted(eligible);
            return new RailingFlipResult(RailingFlipIssue.TransactionFailed);
        }

        _logger.LogInformation(
            "RailingFlip: развёрнуто {Done} из {Total} ограждений; ошибок: {Errors}, не выкуплено: {Worksets}, не найдено: {NotFound}.",
            rows.Count(row => row.Status == RailingRowStatus.Done),
            rows.Count,
            rows.Count(row => row.Status == RailingRowStatus.Error),
            rows.Count(row => row.Status == RailingRowStatus.WorksetNotEditable),
            rows.Count(row => row.Status == RailingRowStatus.NotFound));

        return new RailingFlipResult(RailingFlipIssue.None);
    }

    /// <summary>Builds the table row for one railing; unreadable metadata falls back to empty text.</summary>
    private static RailingRow CreateRow(Document document, Railing railing)
    {
        var typeName = string.Empty;
        try
        {
            var typeId = railing.GetTypeId();
            if (typeId is not null && typeId != ElementId.InvalidElementId)
                typeName = document.GetElement(typeId)?.Name ?? string.Empty;
        }
        catch (Exception)
        {
            // Нечитаемый тип остаётся пустым; строка всё равно пригодна для разворота.
        }

        if (string.IsNullOrEmpty(typeName))
        {
            try
            {
                typeName = railing.Name ?? string.Empty;
            }
            catch (Exception)
            {
                // Имя ограждения может быть недоступно — оставляем пустым.
            }
        }

        var levelName = string.Empty;
        try
        {
            var levelId = railing.LevelId;
            if (levelId is not null && levelId != ElementId.InvalidElementId)
                levelName = (document.GetElement(levelId) as Level)?.Name ?? string.Empty;
        }
        catch (Exception)
        {
            // У ограждения без читаемого уровня уровень остаётся пустым.
        }

        return new RailingRow(
            railing.Id.ToLong(),
            typeName,
            levelName,
            ReadWorksetName(document, railing));
    }

    /// <summary>
    ///     Reverses the railing's trajectory path in place: takes the path curves in reverse order and
    ///     reverses every curve, then assigns the result with <see cref="Railing.SetPath" />. The path
    ///     geometry does not move; for a single straight segment this is the 180° turn of the sketch
    ///     line around its midpoint, and for a multi-segment path it reverses the whole chain without
    ///     disconnecting the corners. Returns <see langword="false" /> and the reason when the path
    ///     cannot be read or assigned.
    /// </summary>
    private static bool TryReversePath(Railing railing, out string error)
    {
        error = string.Empty;

        try
        {
            var path = railing.GetPath();
            if (path is null || path.Count == 0)
            {
                error = RailingFlipText.NoTrajectoryText;
                return false;
            }

            var reversed = new CurveLoop();
            for (var index = path.Count - 1; index >= 0; index--)
            {
                reversed.Append(path[index].CreateReversed());
            }

            railing.SetPath(reversed);
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>The workset name of the element; empty in a non-workshared document or when unreadable.</summary>
    private static string ReadWorksetName(Document document, Element element)
    {
        if (!document.IsWorkshared || document.IsDetached) return string.Empty;

        var worksetId = ReadWorksetId(element);
        if (worksetId == WorksetId.InvalidWorksetId) return string.Empty;

        try
        {
            return document.GetWorksetTable().GetWorkset(worksetId)?.Name ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>
    ///     Checks out the worksets of the given railings that are not owned by the current user.
    ///     Returns the checkout failure message, or <see langword="null" /> when nothing had to be
    ///     checked out or the checkout succeeded.
    /// </summary>
    private string? TryCheckoutWorksets(Document document, IEnumerable<Railing> railings)
    {
        if (!document.IsWorkshared || document.IsDetached) return null;

        var worksetTable = document.GetWorksetTable();
        var worksetsToCheckout = new HashSet<WorksetId>();
        foreach (var railing in railings)
        {
            var worksetId = ReadWorksetId(railing);
            if (worksetId == WorksetId.InvalidWorksetId) continue;

            try
            {
                var workset = worksetTable.GetWorkset(worksetId);
                if (workset is null || workset.IsEditable) continue;
            }
            catch (Exception)
            {
                // Нечитаемый набор отметит проверка строки ниже.
                continue;
            }

            worksetsToCheckout.Add(worksetId);
        }

        if (worksetsToCheckout.Count == 0) return null;

        try
        {
            var checkedOut = WorksharingUtils.CheckoutWorksets(document, worksetsToCheckout.ToList());
            _logger.LogInformation(
                "RailingFlip: выкуплено рабочих наборов: {CheckedOut} из {Requested}.",
                checkedOut.Count,
                worksetsToCheckout.Count);
            return null;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "RailingFlip: не удалось выкупить рабочие наборы перед разворотом.");
            return exception.Message;
        }
    }

    /// <summary>
    ///     Whether the element's workset is owned by the current user. Always true in a document that
    ///     is not workshared.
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

    /// <summary>The railing by id; <see langword="null" /> when it was deleted or the id is not resolvable.</summary>
    private static Railing? FindRailing(Document document, long elementId)
    {
        if (elementId <= 0) return null;

        try
        {
            return document.GetElement(elementId.ToElementId()) as Railing;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Marks the rows attempted in a transaction that Revit did not commit as errors.</summary>
    private static void MarkNotCommitted(IEnumerable<KeyValuePair<RailingRow, Railing>> eligible)
    {
        foreach (var pair in eligible)
        {
            if (pair.Key.Status != RailingRowStatus.Done) continue;

            pair.Key.Status = RailingRowStatus.Error;
            pair.Key.Detail = string.Empty;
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
