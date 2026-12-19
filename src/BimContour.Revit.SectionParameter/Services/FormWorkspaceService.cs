using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Toolkit;
using Nice3point.Revit.Toolkit.Options;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Runs the form workflow commands: enters Revit's in-place form editor and copies forms from
///     another project file.
/// </summary>
public sealed class FormWorkspaceService
{
    private readonly FormCatalogService _catalog = new();
    private readonly ILogger<FormWorkspaceService> _logger;

    public FormWorkspaceService(ILogger<FormWorkspaceService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Starts Revit's in-place form editor — the mode the user builds forms in. Revit asks for the
    ///     form's name first; that name is what the fill writes. Returns <see langword="false" /> when
    ///     Revit cannot post the command right now (another command or a modal dialog is active).
    /// </summary>
    public bool PostBuildForms(UIApplication uiApplication)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));

        var commandId = RevitCommandId.LookupPostableCommandId(PostableCommand.InPlaceMass);
        if (commandId is null)
        {
            _logger.LogWarning("SectionParameter: команда построения форм недоступна в этой версии Revit.");
            return false;
        }

        if (!uiApplication.CanPostCommand(commandId))
        {
            _logger.LogInformation("SectionParameter: Revit сейчас не может запустить режим построения форм.");
            return false;
        }

        uiApplication.PostCommand(commandId);
        _logger.LogInformation("SectionParameter: запущен режим построения форм (InPlaceMass).");
        return true;
    }

    /// <summary>
    ///     Copies the forms of another project file into the current document: opens the file, copies
    ///     its in-place forms and closes the file without saving. Returns the number of copied forms.
    /// </summary>
    public FormLoadResult CopyFormsFromFile(UIApplication uiApplication, string filePath)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("File path is required", nameof(filePath));

        var targetDocument = uiApplication.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("Откройте документ, чтобы загрузить формы.");

        // A file the user already has open is read in place: opening it again returns that document,
        // and closing it afterwards would close the user's own window. The path set captured before
        // the open tells whether OpenDocumentFile actually opened a new document.
        var openPaths = OpenDocumentPaths(uiApplication.Application);
        var sourceDocument = FindOpenDocument(uiApplication.Application, filePath);
        var openedHere = sourceDocument is null;
        try
        {
            sourceDocument ??= uiApplication.Application.OpenDocumentFile(filePath);
            if (sourceDocument is null)
                throw new InvalidOperationException($"Не удалось открыть файл «{filePath}».");

            // OpenDocumentFile returns the already-open document even when the path spelling in the
            // picker did not match it: the document must not be closed in that case.
            if (openedHere && openPaths.Contains(sourceDocument.PathName)) openedHere = false;

            if (IsSameDocument(sourceDocument, targetDocument))
                throw new InvalidOperationException("Выбранный файл уже открыт как текущий документ.");

            var forms = _catalog.ResolveForms(sourceDocument);
            if (forms.Count == 0)
            {
                _logger.LogInformation("SectionParameter: в файле «{File}» нет форм категории «Формы».", filePath);
                return new FormLoadResult(0, 0);
            }

            var duplicateTypeCount = 0;
            var options = new CopyPasteOptions();

            // Without a handler Revit shows the modal «Duplicate types» dialog and the unattended
            // copy hangs on it. Revit offers only «use destination types» or abort as the
            // continuation; merging is the usable one, and the count is reported to the user.
            options.SetDuplicateTypeNamesHandler(new DuplicateTypeNamesHandler(args =>
            {
                duplicateTypeCount += args.GetTypeIds().Count;
                return DuplicateTypeAction.UseDestinationTypes;
            }));

            List<ElementId> copied;
            using (RevitApiContext.BeginFailureSuppressionScope(resolveErrors: false))
            using (var transaction = new Transaction(targetDocument, "SectionParameter: Load forms"))
            {
                transaction.Start();
                copied = new List<ElementId>(forms
                    .Select(form => form.Id)
                    .ToList()
                    .CopyElements(sourceDocument, targetDocument, Transform.Identity, options));
                transaction.Commit();

                // Revit can resolve a failure with a rollback instead of throwing: the copy did not
                // persist, so the caller must not report it as a success.
                if (transaction.GetStatus() != TransactionStatus.Committed)
                    throw new InvalidOperationException("Revit откатил копирование форм — изменения не сохранены.");
            }

            _logger.LogInformation("SectionParameter: скопировано форм из «{File}»: {Count}.", filePath, copied.Count);
            if (duplicateTypeCount > 0)
                _logger.LogWarning(
                    "SectionParameter: при копировании совпали имена типов: {Count} — скопированные формы используют типы текущего документа.",
                    duplicateTypeCount);

            return new FormLoadResult(copied.Count, duplicateTypeCount);
        }
        finally
        {
            if (openedHere) CloseSourceDocument(sourceDocument);
        }
    }

    private void CloseSourceDocument(Document? sourceDocument)
    {
        if (sourceDocument is null) return;

        try
        {
            sourceDocument.Close(false);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "SectionParameter: не удалось закрыть исходный документ.");
        }
    }

    /// <summary>
    ///     The full paths of the already-open documents, captured before a file is opened.
    /// </summary>
    private static HashSet<string> OpenDocumentPaths(Application application)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Document document in application.Documents)
        {
            if (document.PathName.Length > 0) paths.Add(document.PathName);
        }

        return paths;
    }

    /// <summary>
    ///     The already-open document at the path, or null when the file is closed. Compared by full
    ///     path: the file picker and Revit both return one.
    /// </summary>
    private static Document? FindOpenDocument(Application application, string filePath)
    {
        foreach (Document document in application.Documents)
        {
            if (document.PathName.Length > 0
                && string.Equals(document.PathName, filePath, StringComparison.OrdinalIgnoreCase))
                return document;
        }

        return null;
    }

    /// <summary>
    ///     Whether the wrapper points at the target document. Compared by path: both documents here
    ///     come from a file, and a target that has never been saved has no path and never matches.
    /// </summary>
    private static bool IsSameDocument(Document source, Document target) =>
        source.PathName.Length > 0
        && string.Equals(source.PathName, target.PathName, StringComparison.OrdinalIgnoreCase);
}
