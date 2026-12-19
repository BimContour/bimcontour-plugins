using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     Represents the «Результаты» tab: one row per processed element and the selection of the
///     chosen rows in Revit. The shared table behaviour lives in
///     <see cref="ResultsTableViewModel{TRow}" />; this view model adds the fill-specific row feed.
/// </summary>
public sealed partial class ResultsTabViewModel : ResultsTableViewModel<ElementResultRowViewModel>
{
    private readonly ILogger<ResultsTabViewModel> _logger;

    public ResultsTabViewModel(RevitTaskExecutor revit, ILogger<ResultsTabViewModel> logger)
        : base(
            revit,
            noRunMessage: "Запустите заполнение, чтобы увидеть результаты.",
            otherDocumentMessage: "Результаты относятся к другому документу — переключитесь на него или запустите заполнение заново.")
    {
        _logger = logger;
    }

    /// <summary>
    ///     Replaces the table contents with a new run's results of <paramref name="document" />. The
    ///     filters are kept, so a repeated run updates the table under the same filters. The source
    ///     document is remembered, so the selection command cannot hit same-numbered ids in another
    ///     open document.
    /// </summary>
    public void SetResults(IReadOnlyList<ElementResult> results, Document document)
    {
        ShowRows(results.Select(result => new ElementResultRowViewModel(result)), DocumentKey(document));
    }

    /// <summary>
    ///     One row per processed element, so the ids are selected as they are; deleted elements are
    ///     dropped.
    /// </summary>
    protected override ICollection<ElementId> GetExistingElementIds(
        Document document,
        IReadOnlyList<ElementResultRowViewModel> rows) =>
        rows.Select(row => row.Result.ElementId)
            // On Revit 2022/2023 ids above int32.MaxValue read as negatives; GetElement throws on
            // them, so the rows of such elements are skipped (the id cannot be resolved back).
            .Where(id => id > 0)
            .Select(id => id.ToElementId())
            .Where(id => id.ToElement(document) is not null)
            .ToList();

    protected override void LogSelectionError(Exception exception) =>
        _logger.LogError(exception, "Failed to select the result elements in Revit.");
}
