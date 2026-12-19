using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.SmartMarks.Core.Results;
using BimContour.Revit.SmartMarks.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartMarks.ViewModels;

/// <summary>
///     The «Результаты» tab: the last run's rows, filtered and sorted by the shared table behaviour.
/// </summary>
public sealed partial class ResultsTabViewModel : ResultsTableViewModel<TagPlacementRow>
{
    private readonly ILogger<ResultsTabViewModel> _logger;

    [ObservableProperty] private string _summaryText = string.Empty;

    /// <summary>Creates the tab view model.</summary>
    public ResultsTabViewModel(RevitTaskExecutor revit, ILogger<ResultsTabViewModel> logger)
        : base(
            revit,
            noRunMessage: "Расставьте марки, чтобы увидеть результат.",
            otherDocumentMessage: "Результаты относятся к другому документу — переключитесь на него или расставьте марки заново.")
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Replaces the table with the result of a run.</summary>
    public void Show(SmartMarksRunResult result)
    {
        ShowRows(result.Layout.Rows, result.DocumentKey);
        SummaryText = result.Applied
            ? result.Layout.Summary
            : result.Layout.Summary + " Модель не изменена.";
    }

    /// <summary>Clears the summary line together with the table on a document change.</summary>
    protected override void OnReset() => SummaryText = string.Empty;

    /// <summary>
    ///     Selects the tag of each row; a row without a tag (skipped room) selects the room instead, so
    ///     the user can still see where the problem is.
    /// </summary>
    protected override ICollection<ElementId> GetExistingElementIds(
        Document document,
        IReadOnlyList<TagPlacementRow> rows)
    {
        var ids = new List<ElementId>(rows.Count);
        foreach (var row in rows)
        {
            if (row.TagId > 0)
            {
                var tagId = RevitUnits.ToElementId(row.TagId);
                if (document.GetElement(tagId) is not null)
                {
                    ids.Add(tagId);
                    continue;
                }
            }

            if (row.RoomId <= 0) continue;
            var roomId = RevitUnits.ToElementId(row.RoomId);
            if (document.GetElement(roomId) is not null) ids.Add(roomId);
        }

        return ids;
    }

    protected override void LogSelectionError(Exception exception) =>
        _logger.LogError(exception, "SmartMarks: не удалось выделить элементы результатов в Revit.");
}
