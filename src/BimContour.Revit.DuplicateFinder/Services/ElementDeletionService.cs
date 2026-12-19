using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     Deletes the duplicate elements the user selected in the results table. Like
///     <see cref="ElementSelectionService" /> the window is modeless, so the document the rows belong
///     to is compared by <see cref="DocumentIdentity.Key" /> before anything is deleted: element ids
///     are document-local and same-numbered ids in another document are unrelated elements. The plan
///     built by the Core planner already keeps one element of every duplicate group; this service
///     only resolves the ids, opens one transaction and reports what Revit actually deleted.
/// </summary>
public sealed class ElementDeletionService
{
    private const string NoDocumentMessage = "Откройте документ, чтобы удалить дубли.";
    private const string NoElementsMessage = "Элементы не найдены в открытом документе.";
    private const string ReadOnlyMessage = "Документ открыт только для чтения — удалить элементы нельзя.";
    private const string OtherDocumentMessage =
        "Дубли найдены в другом документе — переключитесь на него или выполните проверку заново.";

    /// <summary>
    ///     Revit 2022/2023 can address only int32 ids: an element created later comes back as a negative
    ///     <see cref="long" /> and cannot be deleted there. The message says so instead of pretending
    ///     the row is empty.
    /// </summary>
    private const string UnreadableIdsMessage =
        "Id элементов не читаются в этой версии Revit (на R22/R23 большие Id приходят отрицательными) — удалите элементы вручную в модели.";

    private const string TransactionName = "Поиск дублей: удаление дублей";

    private readonly ILogger<ElementDeletionService> _logger;

    /// <summary>Creates the deletion service.</summary>
    /// <param name="logger">The logger of deletion failures.</param>
    public ElementDeletionService(ILogger<ElementDeletionService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Deletes the elements with the given element ids in the active document inside one
    ///     transaction. Rows of another document are rejected with a message instead of deleting
    ///     unrelated same-numbered elements; ids that the running Revit version cannot address or that
    ///     are already gone are skipped and reported.
    /// </summary>
    /// <param name="uiApplication">The UI application whose active document is modified.</param>
    /// <param name="ids">The element ids of the rows to delete.</param>
    /// <param name="sourceDocumentKey">The document the rows were produced in; null skips the check.</param>
    public DeletionResult Delete(UIApplication uiApplication, IReadOnlyList<long> ids, string? sourceDocumentKey)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (ids is null) throw new ArgumentNullException(nameof(ids));

        var uiDocument = uiApplication.ActiveUIDocument;
        if (uiDocument is null) return DeletionResult.Failed(NoDocumentMessage);

        try
        {
            var document = uiDocument.Document;
            if (sourceDocumentKey is not null
                && !string.Equals(sourceDocumentKey, DocumentIdentity.Key(document), StringComparison.Ordinal))
                return DeletionResult.Failed(OtherDocumentMessage);

            var requestedIds = ids.Distinct().ToList();
            if (requestedIds.Count == 0) return DeletionResult.Failed(NoElementsMessage);
            if (document.IsReadOnly) return DeletionResult.Failed(ReadOnlyMessage);

            var elementIds = new List<ElementId>(requestedIds.Count);
            var skipped = 0;
            foreach (var id in requestedIds)
            {
                if (id <= 0 || !RevitElementIds.TryCreate(id, out var elementId) || document.GetElement(elementId) is null)
                {
                    skipped++;
                    continue;
                }

                elementIds.Add(elementId);
            }

            if (elementIds.Count == 0)
            {
                var allUnreadable = requestedIds.All(id => id <= 0);
                return DeletionResult.Failed(allUnreadable ? UnreadableIdsMessage : NoElementsMessage);
            }

            var deletedIds = new List<long>();
            using (var transaction = new Transaction(document, TransactionName))
            {
                var preprocessor = new DeletionWarningPreprocessor();
                var options = transaction.GetFailureHandlingOptions();
                options.SetFailuresPreprocessor(preprocessor);
                transaction.SetFailureHandlingOptions(options);

                transaction.Start();
                try
                {
                    var deleted = document.Delete(elementIds);
                    if (deleted is null || deleted.Count == 0)
                    {
                        transaction.RollBack();
                        return DeletionResult.Failed(NoElementsMessage);
                    }

                    foreach (var deletedId in deleted)
                    {
                        if (deletedId is null) continue;
                        deletedIds.Add(deletedId.ToLong());
                    }
                }
                catch
                {
                    if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
                    throw;
                }

                if (transaction.Commit() != TransactionStatus.Committed)
                    return DeletionResult.Failed("Не удалось удалить элементы: транзакция не зафиксирована.");

                if (preprocessor.WarningCount > 0)
                {
                    _logger.LogDebug(
                        "DuplicateFinder: удаление дублей сняло предупреждений Revit: {WarningCount} ({Warnings}).",
                        preprocessor.WarningCount,
                        preprocessor.Describe());
                }
            }

            var message = $"Удалено элементов: {deletedIds.Count}.";
            if (skipped > 0) message += $" Пропущено Id: {skipped}.";
            return DeletionResult.Succeeded(message, deletedIds, skipped);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "DuplicateFinder: не удалось удалить дубли.");
            return DeletionResult.Failed($"Не удалось удалить элементы: {exception.Message}");
        }
    }
}
