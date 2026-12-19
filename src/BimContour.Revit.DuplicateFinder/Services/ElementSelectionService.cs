using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     Selects the found elements in the current document. The window is modeless, so the document the
///     rows belong to is compared by <see cref="DocumentIdentity.Key" /> before anything is selected:
///     element ids are document-local and same-numbered ids in another document are unrelated elements.
/// </summary>
public sealed class ElementSelectionService
{
    private const string NoDocumentMessage = "Откройте документ, чтобы выделить элементы.";
    private const string NoRowsMessage = "В таблице нет элементов для выделения.";
    private const string NoElementsMessage = "Элементы не найдены в открытом документе.";

    /// <summary>
    ///     Revit 2022/2023 can address only int32 ids: an element created later comes back as a negative
    ///     <see cref="long" /> and cannot be selected there. The message says so instead of pretending
    ///     the row is empty.
    /// </summary>
    private const string UnreadableIdsMessage =
        "Id элементов не читаются в этой версии Revit (на R22/R23 большие Id приходят отрицательными) — выделите элементы вручную в модели.";

    private const string OtherDocumentMessage =
        "Дубли найдены в другом документе — переключитесь на него или выполните проверку заново.";

    private readonly ILogger<ElementSelectionService> _logger;

    /// <summary>Creates the selection service.</summary>
    /// <param name="logger">The logger of selection failures.</param>
    public ElementSelectionService(ILogger<ElementSelectionService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Selects and shows the elements with the given element ids in the active document. Rows of
    ///     another document are rejected with a message instead of selecting unrelated same-numbered
    ///     elements; ids that the running Revit version cannot address are skipped and reported.
    /// </summary>
    /// <param name="uiApplication">The UI application whose active document is selected in.</param>
    /// <param name="ids">The element ids of the rows to select.</param>
    /// <param name="sourceDocumentKey">The document the rows were produced in; null skips the check.</param>
    public SelectionResult Select(UIApplication uiApplication, IReadOnlyList<long> ids, string? sourceDocumentKey)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (ids is null) throw new ArgumentNullException(nameof(ids));

        var uiDocument = uiApplication.ActiveUIDocument;
        if (uiDocument is null) return SelectionResult.Failed(NoDocumentMessage);

        try
        {
            var document = uiDocument.Document;
            if (sourceDocumentKey is not null
                && !string.Equals(sourceDocumentKey, DocumentIdentity.Key(document), StringComparison.Ordinal))
                return SelectionResult.Failed(OtherDocumentMessage);

            var requestedIds = ids.Distinct().ToList();
            if (requestedIds.Count == 0) return SelectionResult.Failed(NoRowsMessage);

            if (requestedIds.Count > DuplicateFinderConstants.MaxSelectInRevitCount)
                return SelectionResult.Failed(
                    $"Выделение в Revit ограничено {DuplicateFinderConstants.MaxSelectInRevitCount} элементами, отмечено {requestedIds.Count}.");

            var elementIds = new List<ElementId>(requestedIds.Count);
            foreach (var id in requestedIds)
            {
                if (id <= 0) continue;
                if (!RevitElementIds.TryCreate(id, out var elementId)) continue;
                if (document.GetElement(elementId) is null) continue;

                elementIds.Add(elementId);
            }

            if (elementIds.Count == 0)
            {
                var allUnreadable = requestedIds.All(id => id <= 0);
                return SelectionResult.Failed(allUnreadable ? UnreadableIdsMessage : NoElementsMessage);
            }

            uiDocument.Selection.SetElementIds(elementIds);
            uiDocument.ShowElements(elementIds);

            var skippedCount = requestedIds.Count - elementIds.Count;
            var message = $"Выделено элементов: {elementIds.Count}.";
            if (skippedCount > 0) message += $" Пропущено Id: {skippedCount}.";

            return SelectionResult.Succeeded(message, elementIds.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "DuplicateFinder: не удалось выделить элементы в модели.");
            return SelectionResult.Failed($"Не удалось выделить элементы: {exception.Message}");
        }
    }

}
