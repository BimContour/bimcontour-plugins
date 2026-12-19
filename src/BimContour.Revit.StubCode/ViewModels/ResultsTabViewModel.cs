using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.StubCode.Core.Planning;
using BimContour.Revit.StubCode.Core.Results;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.StubCode.ViewModels;

/// <summary>
///     Represents the «Результаты» tab: the preview of a check run or the outcome of a write run, one
///     row per empty element, and the selection of the chosen rows in Revit. The shared table
///     behaviour lives in <see cref="ResultsTableViewModel{TRow}" />; this view model adds the
///     plugin-specific row feed and the summary line.
/// </summary>
public sealed partial class ResultsTabViewModel : ResultsTableViewModel<StubResultRowViewModel>
{
    private readonly ILogger<ResultsTabViewModel> _logger;

    public ResultsTabViewModel(RevitTaskExecutor revit, ILogger<ResultsTabViewModel> logger)
        : base(
            revit,
            noRunMessage: "Нажмите «Проверить» или «Записать код», чтобы увидеть результаты.",
            otherDocumentMessage: "Результаты относятся к другому документу — переключитесь на него или запустите проверку заново.")
    {
        _logger = logger;
    }

    /// <summary>The one-line summary of the last run, shown above the table.</summary>
    [ObservableProperty] private string _summaryText = string.Empty;

    /// <summary>
    ///     Replaces the table with the preview of <paramref name="plan" />: what the write would do,
    ///     without changing the model. The source document is remembered, so the selection command
    ///     cannot hit same-numbered ids in another open document.
    /// </summary>
    public void ShowPlan(StubCodePlan plan, string summary, string? documentKey)
    {
        ShowRows(plan.Rows.Select(StubResultRowViewModel.FromPlan), documentKey);
        SummaryText = summary;
    }

    /// <summary>
    ///     Replaces the table with the outcome of <paramref name="result" />: the actual status of
    ///     every planned element after the write.
    /// </summary>
    public void ShowRun(StubRunResult result, string summary, string? documentKey)
    {
        ShowRows(result.Rows.Select(StubResultRowViewModel.FromResult), documentKey);
        SummaryText = summary;
    }

    /// <summary>Clears the summary line together with the table on a document change.</summary>
    protected override void OnReset() => SummaryText = string.Empty;

    /// <summary>
    ///     One row per planned element, so the ids are selected as they are; elements whose id reads
    ///     negative (long ids truncated on Revit 2022/2023) and deleted elements are dropped.
    /// </summary>
    protected override ICollection<ElementId> GetExistingElementIds(
        Document document,
        IReadOnlyList<StubResultRowViewModel> rows) =>
        rows.Select(row => row.Id)
            .Where(id => id > 0)
            .Select(id => id.ToElementId())
            .Where(id => id.ToElement(document) is not null)
            .ToList();

    protected override void LogSelectionError(Exception exception) =>
        _logger.LogError(exception, "StubCode: не удалось выделить элементы результатов в Revit.");
}
