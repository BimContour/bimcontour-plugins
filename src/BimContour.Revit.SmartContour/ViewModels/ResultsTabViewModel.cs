using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.SmartContour.Core.Results;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartContour.ViewModels;

/// <summary>
///     The «Результаты» tab: the contour lines of the last run, their role, length and source
///     elements. The shared table behaviour — filters, empty state, document tracking — comes from
///     <see cref="ResultsTableViewModel{TRow}" />; this view model adds the summary line and the
///     row feed.
/// </summary>
public sealed partial class ResultsTabViewModel : ResultsTableViewModel<ContourRow>
{
    private readonly ILogger<ResultsTabViewModel> _logger;

    [ObservableProperty] private string _summaryText = string.Empty;

    public ResultsTabViewModel(RevitTaskExecutor revit, ILogger<ResultsTabViewModel> logger)
        : base(
            revit,
            noRunMessage: "Постройте контур обрезки или контур перекрытий, чтобы увидеть результаты.",
            otherDocumentMessage: "Результаты относятся к другому документу — переключитесь на него или постройте контур заново.")
    {
        _logger = logger;
    }

    /// <summary>Replaces the table with the result of a run.</summary>
    public void Show(ContourRunResult result, string? documentKey)
    {
        ShowRows(result.Rows, documentKey);
        SummaryText = result.Summary;
    }

    /// <summary>Clears the summary line together with the table on a document change.</summary>
    protected override void OnReset() => SummaryText = string.Empty;

    /// <summary>The contour rows carry no element selection: the run itself changes the view/model.</summary>
    protected override ICollection<ElementId> GetExistingElementIds(
        Document document,
        IReadOnlyList<ContourRow> rows) =>
        Array.Empty<ElementId>();

    protected override void LogSelectionError(Exception exception) =>
        _logger.LogError(exception, "SmartContour: не удалось выделить элементы результатов в Revit.");
}
