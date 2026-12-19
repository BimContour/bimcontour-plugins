using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     Represents the «Результаты» tab: one row per transferred value and the selection of the
///     chosen rows in Revit. The shared table behaviour lives in
///     <see cref="ResultsTableViewModel{TRow}" />; this view model adds the run summary and the
///     transfer-specific source id.
/// </summary>
public sealed partial class ResultsViewModel : ResultsTableViewModel<ResultRowItem>
{
    private readonly ILogger<ResultsViewModel> _logger;

    [ObservableProperty] private string _summary = string.Empty;

    public ResultsViewModel(RevitTaskExecutor revit, ILogger<ResultsViewModel> logger)
        : base(
            revit,
            noRunMessage: "Запустите перенос, чтобы увидеть результаты.",
            otherDocumentMessage: "Результаты относятся к другому документу — переключитесь на него или запустите перенос заново.")
    {
        _logger = logger;
    }

    /// <summary>
    ///     Replaces the table contents with a new run's results. The filters are kept, so a repeated
    ///     run updates the table under the same filters. The source document is remembered, so the
    ///     selection command cannot hit same-numbered ids in another open document.
    /// </summary>
    public void Show(TransferResult result)
    {
        ShowRows(result.Rows.Select(row => new ResultRowItem(row)), ActiveDocumentKey);

        var summary = $"Применено: {result.AppliedCount}";
        if (result.ConvertedCount > 0)
            summary += $", преобразовано: {result.ConvertedCount}";

        Summary = summary + $", без изменений: {result.NoChangeCount}, " +
                  $"пропущено: {result.SkippedCount}, ошибок: {result.FailedCount}.";
    }

    /// <summary>The summary belongs to the last run, so a document switch clears it with the rows.</summary>
    protected override void OnReset() => Summary = string.Empty;

    /// <summary>
    ///     Rows of one run may repeat the source element, so only unique ids are selected. Deleted
    ///     elements are dropped.
    /// </summary>
    protected override ICollection<ElementId> GetExistingElementIds(Document document, IReadOnlyList<ResultRowItem> rows) =>
        rows.Select(row => row.SourceElementId)
            .Distinct()
            .Select(id => id.ToElementId())
            .Where(id => id.ToElement(document) is not null)
            .ToList();

    protected override void LogSelectionError(Exception exception) =>
        _logger.LogError(exception, "Failed to select the result elements in Revit.");
}
