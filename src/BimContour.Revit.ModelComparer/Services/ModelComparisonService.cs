using Autodesk.Revit.UI;
using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Models;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer.Services;

/// <summary>
///     Runs one comparison of two open models: resolves both documents by their
///     <see cref="DocumentIdentity.Key" /> among the open documents, reads their snapshots and runs
///     the Core comparator. Runs on the Revit thread; the whole run is read-only.
/// </summary>
public sealed class ModelComparisonService
{
    private const string OriginalReadPhase = "Чтение старой модели…";
    private const string ModifiedReadPhase = "Чтение новой модели…";
    private const string NoOriginalDocumentMessage =
        "Старая модель не найдена среди открытых документов — возможно, она закрыта. Обновите список моделей и повторите сравнение.";
    private const string NoModifiedDocumentMessage =
        "Новая модель не найдена среди открытых документов — возможно, она закрыта. Обновите список моделей и повторите сравнение.";
    private const string SameDocumentMessage =
        "Выбрана одна и та же модель — для сравнения нужны две разные модели.";

    private readonly ModelSnapshotReader _snapshotReader;
    private readonly ModelComparator _comparator = new();
    private readonly ILogger<ModelComparisonService> _logger;

    /// <summary>Creates the comparison service.</summary>
    /// <param name="snapshotReader">Reads the snapshot of each model on the Revit thread.</param>
    /// <param name="logger">The logger of the run summary.</param>
    public ModelComparisonService(ModelSnapshotReader snapshotReader, ILogger<ModelComparisonService> logger)
    {
        _snapshotReader = snapshotReader;
        _logger = logger;
    }

    /// <summary>
    ///     Compares the two models identified by their document keys. Both documents must still be
    ///     open: a document closed after the model list was refreshed is reported as an
    ///     <see cref="InvalidOperationException" /> with a user-facing message. When
    ///     <paramref name="includeLinkedElements" /> is set, the elements of the loaded directly
    ///     linked models take part in the comparison, and the run result carries the link lists of
    ///     both models.
    /// </summary>
    /// <param name="uiApplication">The UI application whose open documents are compared.</param>
    /// <param name="originalDocumentKey">The <see cref="DocumentIdentity.Key" /> of the old model.</param>
    /// <param name="modifiedDocumentKey">The <see cref="DocumentIdentity.Key" /> of the new model.</param>
    /// <param name="codeParameterName">
    ///     The classification code parameter name; an empty value falls back to
    ///     <see cref="ModelComparerConstants.DefaultCodeParameterName" />.
    /// </param>
    /// <param name="includeLinkedElements">
    ///     Whether the elements of the loaded linked models of both documents take part in the
    ///     comparison; every linked document is read by its own parameters and category settings.
    /// </param>
    /// <param name="includeGeometry">
    ///     Whether the geometry fingerprint of every element is read and compared. The geometry is a
    ///     dimension of its own: it is compared for every matched pair regardless of its code.
    /// </param>
    /// <param name="progress">
    ///     Optional progress: the read phase and the processed/total element counts of each model and
    ///     of each loaded link read inside it.
    /// </param>
    /// <returns>The report of the run with the identities, titles and links of both models.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">
    ///     A model is no longer open or both keys name the same document.
    /// </exception>
    public ComparisonRunResult Compare(
        UIApplication uiApplication,
        string originalDocumentKey,
        string modifiedDocumentKey,
        string codeParameterName,
        bool includeLinkedElements,
        bool includeGeometry,
        Action<string, int, int>? progress = null)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (originalDocumentKey is null) throw new ArgumentNullException(nameof(originalDocumentKey));
        if (modifiedDocumentKey is null) throw new ArgumentNullException(nameof(modifiedDocumentKey));

        if (string.Equals(originalDocumentKey, modifiedDocumentKey, StringComparison.Ordinal))
            throw new InvalidOperationException(SameDocumentMessage);

        var parameterName = string.IsNullOrWhiteSpace(codeParameterName)
            ? ModelComparerConstants.DefaultCodeParameterName
            : codeParameterName.Trim();

        var originalDocument = FindOpenDocument(uiApplication, originalDocumentKey, NoOriginalDocumentMessage);
        var modifiedDocument = FindOpenDocument(uiApplication, modifiedDocumentKey, NoModifiedDocumentMessage);

        progress?.Invoke(OriginalReadPhase, 0, 0);
        var original = _snapshotReader.ReadWithLinks(
            originalDocument,
            parameterName,
            includeLinkedElements,
            PhaseProgressReporter(progress, OriginalReadPhase),
            includeGeometry);

        progress?.Invoke(ModifiedReadPhase, 0, 0);
        var modified = _snapshotReader.ReadWithLinks(
            modifiedDocument,
            parameterName,
            includeLinkedElements,
            PhaseProgressReporter(progress, ModifiedReadPhase),
            includeGeometry);

        var report = _comparator.Compare(original.Elements, modified.Elements);

        _logger.LogInformation(
            "ModelComparer: сравнение завершено — элементов в старой модели: {OriginalCount}, в том числе из связей: {OriginalLinkElementCount} (связей: {OriginalLinkCount}); в новой: {ModifiedCount}, в том числе из связей: {ModifiedLinkElementCount} (связей: {ModifiedLinkCount}); расхождений: {DifferenceCount}; геометрия изменилась у {GeometryChangedCount} пар, без изменений: {GeometryEqualCount}, не прочитана: {GeometryUnavailableCount}.",
            report.Summary.OriginalElementCount,
            LinkElementCount(original.Links),
            original.Links.Count,
            report.Summary.ModifiedElementCount,
            LinkElementCount(modified.Links),
            modified.Links.Count,
            report.Summary.DifferenceCount,
            report.Summary.GeometryChangedCount,
            report.Summary.GeometryEqualCount,
            report.Summary.GeometryUnavailableCount);

        return new ComparisonRunResult(
            report,
            originalDocumentKey,
            modifiedDocumentKey,
            ReadTitle(originalDocument),
            ReadTitle(modifiedDocument),
            includeLinkedElements,
            original.Links,
            modified.Links,
            includeGeometry);
    }

    /// <summary>
    ///     Keeps the phase text of the comparison while forwarding the element counts the snapshot
    ///     reader reports: one progress bar serves both models. A nested linked-model read names the
    ///     link itself, so that message replaces the phase while it lasts — the progress window has a
    ///     single message line, and the link being read is what the user waits for.
    /// </summary>
    private static Action<string, int, int>? PhaseProgressReporter(
        Action<string, int, int>? progress,
        string phase)
    {
        if (progress is null) return null;

        return (message, processed, total) =>
            progress(IsLinkReadMessage(message) ? message : phase, processed, total);
    }

    /// <summary>Whether the reader's progress message names a linked model rather than the compared one.</summary>
    private static bool IsLinkReadMessage(string message) =>
        message.StartsWith(ModelSnapshotReader.LinkReadProgressPrefix, StringComparison.Ordinal);

    /// <summary>The number of elements the loaded links of one model added to its snapshot.</summary>
    private static int LinkElementCount(IReadOnlyList<LinkSnapshotInfo> links)
    {
        var count = 0;
        foreach (var link in links)
        {
            count += link.ElementCount;
        }

        return count;
    }

    /// <summary>
    ///     Finds the open document by its key. The document wrapper of one API context cannot be
    ///     compared by reference with another context's wrapper, so the key is the only identity.
    /// </summary>
    private static Document FindOpenDocument(
        UIApplication uiApplication,
        string documentKey,
        string notFoundMessage)
    {
        foreach (Document document in uiApplication.Application.Documents)
        {
            try
            {
                if (string.Equals(DocumentIdentity.Key(document), documentKey, StringComparison.Ordinal))
                    return document;
            }
            catch (Exception)
            {
                // A document that is closing no longer identifies itself; it is not the target.
            }
        }

        throw new InvalidOperationException(notFoundMessage);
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
