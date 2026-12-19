using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     The per-document settings persistence of the «Планы»/«3D» tabs: the chosen view template and
///     the «Планы» filter checkbox, stored next to the fill settings so the window opens with the
///     last used choice.
/// </summary>
public abstract partial class LevelViewsTabViewModel
{
    /// <summary>
    ///     Stores the chosen template and checkbox state in the document's settings. Reads the
    ///     current settings first so the other tab's choice and the fill settings survive. When the
    ///     document has no settings yet, the payload starts from the «Настройка» tab's state — but
    ///     only its parameter name and level assignments are carried over: the scope and the excluded
    ///     categories stay at their defaults until the «Параметризация» tab saves them.
    /// </summary>
    private void PersistViewSettings(long? templateId, bool applyFilter)
    {
        // Captured on the UI thread: the posted action runs later, when the tabs may differ.
        var document = _uiApplication?.ActiveUIDocument?.Document;
        if (document is null) return;

        var documentKey = DocumentKey(document);
        var parameterName = _setupTab.TargetParameterName.Trim();
        var assignments = _setupTab.ToPlanRows()
            .Select(row => new LevelAssignment(row.Key, row.IsIncluded, row.Value))
            .ToList();

        _revit.Post(() => PersistViewSettings(documentKey, templateId, applyFilter, parameterName, assignments));
    }

    private void PersistViewSettings(
        string documentKey,
        long? templateId,
        bool applyFilter,
        string parameterName,
        IReadOnlyList<LevelAssignment> assignments)
    {
        try
        {
            var document = _uiApplication?.ActiveUIDocument?.Document;

            // The user may have switched documents while the selection change was queued.
            if (document is null || DocumentKey(document) != documentKey) return;

            var store = new LevelSettingsStore(document);
            var stored = store.Load();
            var updated = BuildUpdatedSettings(stored, templateId, applyFilter, parameterName, assignments);

            using var transaction = new Transaction(document, "LevelParameter: Save settings");
            transaction.Start();
            if (!store.Save(updated))
                _logger.LogWarning("LevelParameter: настройки не сохранены в документ.");
            transaction.Commit();

            if (transaction.GetStatus() != TransactionStatus.Committed)
                _logger.LogWarning("LevelParameter: сохранение настроек откачено Revit.");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to persist the view tab settings.");
        }
    }

    /// <summary>
    ///     The document's identity for the deferred save: the full path, or the title for a document
    ///     that has never been saved.
    /// </summary>
    private static string DocumentKey(Document document) =>
        document.PathName.Length > 0 ? document.PathName : document.Title;

    private LevelParameterSettings BuildUpdatedSettings(
        LevelParameterSettings? stored,
        long? templateId,
        bool applyFilter,
        string parameterName,
        IReadOnlyList<LevelAssignment> assignments) =>
        new(
            stored?.TargetParameterName ?? parameterName,
            stored?.Scope ?? LevelScope.AllInProject,
            stored?.Assignments ?? assignments,
            stored?.ExcludedCategoryIds ?? Array.Empty<long>(),
            Kind == LevelViewKind.FloorPlan ? templateId : stored?.PlanTemplateId,
            Kind == LevelViewKind.ThreeD ? templateId : stored?.ThreeDTemplateId,

            // The checkbox belongs to the «Планы» tab only: the other tab's save must keep the
            // stored choice instead of overwriting it with its own default.
            Kind == LevelViewKind.FloorPlan ? applyFilter : stored?.PlanApplyFilter ?? true);

    private long? StoredTemplateId(LevelParameterSettings? stored) =>
        Kind == LevelViewKind.FloorPlan ? stored?.PlanTemplateId : stored?.ThreeDTemplateId;

    private bool StoredApplyFilter(LevelParameterSettings? stored) =>
        Kind == LevelViewKind.FloorPlan ? stored?.PlanApplyFilter ?? true : true;

    /// <summary>
    ///     Restores the stored checkbox state without writing the document back: the loaded value
    ///     must not be persisted by the very change that loads it.
    /// </summary>
    private void RestoreApplyFilter(bool value)
    {
        _suppressPersist = true;
        try
        {
            ApplyFilter = value;
        }
        finally
        {
            _suppressPersist = false;
        }
    }
}
