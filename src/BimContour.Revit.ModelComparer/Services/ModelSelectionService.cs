using Autodesk.Revit.UI;
using BimContour.Revit.ModelComparer.Models;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer.Services;

/// <summary>
///     Selects the reported elements in the old or the new model. The window is modeless, so the
///     target document is resolved by <see cref="DocumentIdentity.Key" /> among the open documents
///     and activated when it is not the active one: element ids are document-local and same-numbered
///     ids in the other model are unrelated elements.
///     The selection is a user-facing operation and never throws: every failure, including an
///     unexpected one, comes back as a <see cref="SelectionOutcome.Failed" /> message.
/// </summary>
public sealed class ModelSelectionService
{
    private const string NoApplicationMessage =
        "Не удалось получить доступ к Revit — закройте и откройте окно плагина заново.";

    private const string NoDocumentKeyMessage =
        "Модель для выделения не определена — выполните сравнение заново.";

    private const string NoElementsMessage = "Нет элементов для выделения.";

    private const string DocumentNotFoundMessage =
        "Модель не найдена среди открытых документов — возможно, она закрыта. Обновите список моделей и выполните сравнение заново.";

    private const string ActivationFailedMessage =
        "Не удалось переключиться на модель — активируйте её в Revit и повторите выделение.";

    /// <summary>
    ///     Revit 2022/2023 can address only int32 ids: an element created later comes back as a
    ///     negative <see cref="long" /> and cannot be resolved there. The message says so instead of
    ///     pretending the rows are empty.
    /// </summary>
    private const string UnreadableIdsMessage =
        "Id элементов не читаются в этой версии Revit (на R22/R23 большие Id приходят отрицательными) — выделите элементы вручную в модели.";

    private const string NoElementsInDocumentMessage =
        "Элементы не найдены в модели — она могла измениться. Выполните сравнение заново.";

    private readonly ILogger<ModelSelectionService> _logger;

    /// <summary>Creates the selection service.</summary>
    /// <param name="logger">The logger of failed selections.</param>
    public ModelSelectionService(ILogger<ModelSelectionService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Activates the target model when needed and selects the given elements in it. Only existing
    ///     elements are selected; non-positive ids and ids the running Revit version cannot address
    ///     are skipped and reported. The active view is not changed: the selection is applied without
    ///     zooming to the elements or opening another view.
    /// </summary>
    /// <param name="uiApplication">The UI application whose open documents are searched.</param>
    /// <param name="targetDocumentKey">The <see cref="DocumentIdentity.Key" /> of the model to select in.</param>
    /// <param name="elementIds">The element ids of the rows to select.</param>
    public SelectionOutcome Select(
        UIApplication uiApplication,
        string targetDocumentKey,
        IReadOnlyList<long> elementIds)
    {
        try
        {
            if (uiApplication is null) return SelectionOutcome.Failed(NoApplicationMessage);
            if (string.IsNullOrWhiteSpace(targetDocumentKey)) return SelectionOutcome.Failed(NoDocumentKeyMessage);
            if (elementIds is null) return SelectionOutcome.Failed(NoElementsMessage);

            var requestedIds = elementIds.Distinct().ToList();
            if (requestedIds.Count == 0) return SelectionOutcome.Failed(NoElementsMessage);

            if (requestedIds.Count > ModelComparerConstants.MaxSelectInRevitCount)
                return SelectionOutcome.Failed(
                    $"Выделение в Revit ограничено {ModelComparerConstants.MaxSelectInRevitCount} элементами, выбрано {requestedIds.Count} — сузьте выбор фильтрами.");

            var targetDocument = FindOpenDocument(uiApplication, targetDocumentKey);
            if (targetDocument is null) return SelectionOutcome.Failed(DocumentNotFoundMessage);

            var activationFailure = Activate(uiApplication, targetDocument, targetDocumentKey);
            if (activationFailure is not null) return SelectionOutcome.Failed(activationFailure);

            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null) return SelectionOutcome.Failed(ActivationFailedMessage);

            var document = uiDocument.Document;
            if (!IsDocument(document, targetDocumentKey)) return SelectionOutcome.Failed(ActivationFailedMessage);

            var selectedIds = ResolveElementIds(document, requestedIds, out var unreadableCount);
            if (selectedIds.Count == 0)
                return SelectionOutcome.Failed(
                    unreadableCount == requestedIds.Count ? UnreadableIdsMessage : NoElementsInDocumentMessage);

            uiDocument.Selection.SetElementIds(selectedIds);

            var skippedCount = requestedIds.Count - selectedIds.Count;
            var message = $"Выделено элементов: {selectedIds.Count}.";
            if (skippedCount > 0) message += $" Пропущено Id: {skippedCount}.";

            _logger.LogInformation(
                "ModelComparer: выделено {Count} элементов в модели «{Title}».",
                selectedIds.Count,
                ReadTitle(document));

            return SelectionOutcome.Succeeded(message, selectedIds.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ModelComparer: не удалось выделить элементы в модели.");
            return SelectionOutcome.Failed($"Не удалось выделить элементы: {exception.Message}");
        }
    }

    /// <summary>
    ///     Activates the target document when another document is active. The target is identified by
    ///     key and not by path: the key matched the open document already, the path only tells Revit
    ///     which open document to bring to the front. A document that was not saved has no path and
    ///     cannot be activated.
    /// </summary>
    /// <returns>The failure message, or <see langword="null" /> when the target document is active.</returns>
    private static string? Activate(
        UIApplication uiApplication,
        Document targetDocument,
        string targetDocumentKey)
    {
        var activeDocument = uiApplication.ActiveUIDocument?.Document;
        if (IsDocument(activeDocument, targetDocumentKey)) return null;

        var pathName = ReadPathName(targetDocument);
        if (pathName.Length == 0)
            return $"Модель «{ReadTitle(targetDocument)}» не сохранена на диск — переключиться на неё нельзя. Сохраните модель и повторите выделение.";

        uiApplication.OpenAndActivateDocument(pathName);
        return null;
    }

    /// <summary>
    ///     The Revit ids of the elements that still exist in the document. Non-positive ids and ids
    ///     above the addressable range of the running Revit version are counted as unreadable, ids of
    ///     deleted elements are skipped silently — the model may have changed since the comparison.
    /// </summary>
    private static List<ElementId> ResolveElementIds(
        Document document,
        IReadOnlyList<long> requestedIds,
        out int unreadableCount)
    {
        var elementIds = new List<ElementId>(requestedIds.Count);
        unreadableCount = 0;

        foreach (var id in requestedIds)
        {
            if (id <= 0 || !TryCreateElementId(id, out var elementId))
            {
                unreadableCount++;
                continue;
            }

            if (elementId.ToElementOrDefault(document) is null) continue;

            elementIds.Add(elementId);
        }

        return elementIds;
    }

    /// <summary>The open document with the given key; <see langword="null" /> when it is not open.</summary>
    private static Document? FindOpenDocument(UIApplication uiApplication, string documentKey)
    {
        foreach (Document document in uiApplication.Application.Documents)
        {
            if (IsDocument(document, documentKey)) return document;
        }

        return null;
    }

    /// <summary>
    ///     Whether the document is the one the key names. The document wrapper of one API context
    ///     cannot be compared by reference with another context's wrapper, so the key is the only
    ///     identity; a document that is closing no longer identifies itself and is not a match.
    /// </summary>
    private static bool IsDocument(Document? document, string documentKey)
    {
        if (document is null) return false;

        try
        {
            return string.Equals(DocumentIdentity.Key(document), documentKey, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Builds the Revit id for a positive <see cref="long" /> value. Revit 2022/2023 carry ids as
    ///     int32 only, so a larger value cannot be resolved there and is skipped instead of being
    ///     truncated into a different element.
    /// </summary>
    private static bool TryCreateElementId(long value, out ElementId elementId)
    {
#if REVIT2024_OR_GREATER
        elementId = new ElementId(value);
        return true;
#else
        if (value > int.MaxValue)
        {
            elementId = ElementId.InvalidElementId;
            return false;
        }

        elementId = new ElementId((int)value);
        return true;
#endif
    }

    /// <summary>The document file path; empty for a document that was not saved yet.</summary>
    private static string ReadPathName(Document document)
    {
        try
        {
            return document.PathName ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>The document title; an unreadable title reads as an empty string.</summary>
    private static string ReadTitle(Document document)
    {
        try
        {
            return document.Title ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }
}
