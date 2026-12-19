using Autodesk.Revit.UI;
using BimContour.Revit.ModelComparer.Models;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer.Services;

/// <summary>
///     Lists the project documents open in the Revit session for the «Старая модель» / «Новая модель»
///     pickers. Run on the Revit thread: it walks the open documents of the application and reads
///     their titles and paths.
/// </summary>
public sealed class DocumentCatalogService
{
    private readonly ILogger<DocumentCatalogService> _logger;

    /// <summary>Creates the catalog service.</summary>
    /// <param name="logger">The logger of skipped documents.</param>
    public DocumentCatalogService(ILogger<DocumentCatalogService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     The open project documents sorted by title; family documents are not compared and are
    ///     left out. A document that cannot be read (it is closing) is skipped instead of failing the
    ///     list. Each entry carries the <c>DocumentIdentity.Key</c> the comparison resolves it by.
    /// </summary>
    /// <param name="uiApplication">The UI application whose open documents are listed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="uiApplication" /> is <see langword="null" />.</exception>
    public IReadOnlyList<OpenDocumentInfo> GetOpenDocuments(UIApplication uiApplication)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));

        var documents = new List<OpenDocumentInfo>();
        foreach (Document document in uiApplication.Application.Documents)
        {
            try
            {
                if (document.IsFamilyDocument) continue;

                documents.Add(new OpenDocumentInfo(
                    DocumentIdentity.Key(document) ?? string.Empty,
                    document.Title ?? string.Empty,
                    document.PathName ?? string.Empty));
            }
            catch (Exception exception)
            {
                // A document that is closing no longer identifies itself; it is skipped, not reported.
                _logger.LogDebug(exception, "ModelComparer: открытый документ не прочитан и пропущен в списке.");
            }
        }

        documents.Sort(CompareByTitle);
        return documents;
    }

    /// <summary>
    ///     The open project document with the given <see cref="DocumentIdentity.Key" />, or
    ///     <see langword="null" /> when it is not open. The document is only resolved, never
    ///     activated: parameter reading must not switch the active model. A document that is closing
    ///     no longer identifies itself and is not a match.
    /// </summary>
    /// <param name="uiApplication">The UI application whose open documents are searched.</param>
    /// <param name="documentKey">The <see cref="DocumentIdentity.Key" /> to find.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="uiApplication" /> or <paramref name="documentKey" /> is
    ///     <see langword="null" />.
    /// </exception>
    public Document? FindOpenDocument(UIApplication uiApplication, string documentKey)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (documentKey is null) throw new ArgumentNullException(nameof(documentKey));

        foreach (Document document in uiApplication.Application.Documents)
        {
            try
            {
                if (string.Equals(DocumentIdentity.Key(document), documentKey, StringComparison.Ordinal))
                    return document;
            }
            catch (Exception exception)
            {
                // A document that is closing no longer identifies itself; it cannot be the match.
                _logger.LogDebug(
                    exception,
                    "ModelComparer: открытый документ не прочитан и пропущен при поиске по ключу.");
            }
        }

        return null;
    }

    /// <summary>The picker order: by title, ignoring case; the key breaks the tie of equal titles.</summary>
    private static int CompareByTitle(OpenDocumentInfo left, OpenDocumentInfo right)
    {
        var result = string.Compare(left.Title, right.Title, StringComparison.OrdinalIgnoreCase);
        return result != 0 ? result : string.CompareOrdinal(left.Key, right.Key);
    }
}
