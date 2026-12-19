using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.RoomPurpose.Core.Definitions;
using BimContour.Revit.RoomPurpose.Core.Rules;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     Computes and applies the fill: lists the document's parameter names for the combos and, for
///     every element the filter includes, resolves the value by the ordered rules and writes it into
///     the target parameter, then persists the settings — all inside a single transaction.
/// </summary>
public sealed class RoomPurposeEngine
{
    private readonly PurposeElementCatalogService _catalog;
    private readonly RoomPurposeApplier _applier;

    public RoomPurposeEngine(ILogger<RoomPurposeEngine> logger, PurposeElementCatalogService catalog)
    {
        _catalog = catalog;
        _applier = new RoomPurposeApplier(logger, catalog);
    }

    /// <summary>
    ///     Lists the names of instance text/integer parameters available in the document, for the
    ///     combo suggestions.
    /// </summary>
    public IReadOnlyList<string> ListParameterNames(Document document) => _catalog.ListParameterNames(document);

    /// <summary>
    ///     Applies the settings: resolves and writes the value for every included element and saves
    ///     the settings into the document, all in one transaction.
    /// </summary>
    public RoomFillSummary Apply(Document document, PurposeRuleSet settings, Action<ProgressReport>? progress = null) =>
        _applier.Apply(document, settings, progress);

    /// <summary>
    ///     Applies one fill rule only: writes its value to the elements the rule matches and leaves the
    ///     other elements untouched, saving the settings into the document in the same transaction.
    /// </summary>
    public RoomFillSummary AssignRule(
        Document document,
        PurposeRuleSet settings,
        PurposeRule rule,
        Action<ProgressReport>? progress = null) =>
        _applier.AssignRule(document, settings, rule, progress);
}
