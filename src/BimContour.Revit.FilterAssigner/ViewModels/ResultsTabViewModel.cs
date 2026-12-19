using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Models;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     Represents the «Результаты» tab: one row per written value and the selection of the chosen
///     rows in Revit. The shared table behaviour lives in <see cref="ResultsTableViewModel{TRow}" />;
///     this view model adds the run summary. A batch run shows every preset's rows together and
///     summarises each preset separately.
/// </summary>
public sealed partial class ResultsTabViewModel : ResultsTableViewModel<AssignmentResultRowViewModel>
{
    private readonly ILogger<ResultsTabViewModel> _logger;

    [ObservableProperty] private string _summary = string.Empty;

    public ResultsTabViewModel(RevitTaskExecutor revit, ILogger<ResultsTabViewModel> logger)
        : base(
            revit,
            noRunMessage: "Запустите назначение, чтобы увидеть результаты.",
            otherDocumentMessage: "Результаты относятся к другому документу — переключитесь на него или запустите назначение заново.")
    {
        _logger = logger;
    }

    /// <summary>
    ///     Replaces the table contents with a new run's results: the rows of every successful preset
    ///     carry the preset name, so the batch outcome is reviewed in one table. The filters are kept,
    ///     so a repeated run updates the table under the same filters. The source document is
    ///     remembered, so the selection command cannot hit same-numbered ids in another open document.
    /// </summary>
    public void Show(AssignmentRunResult run)
    {
        var rows = new List<AssignmentResultRowViewModel>();
        foreach (var preset in run.Presets)
        {
            if (preset.Result is null) continue;

            foreach (var row in preset.Result.Rows)
                rows.Add(new AssignmentResultRowViewModel(row, preset.Name));
        }

        ShowRows(rows, ActiveDocumentKey);
        Summary = Describe(run);
    }

    /// <summary>The summary belongs to the last run, so a document switch clears it with the rows.</summary>
    protected override void OnReset() => Summary = string.Empty;

    /// <summary>
    ///     The summary of the run: a single run keeps the one-line wording it had before batch mode;
    ///     a batch run gets one line per preset (a refused preset reports its error) plus the totals.
    /// </summary>
    private static string Describe(AssignmentRunResult run)
    {
        if (!run.IsBatch && run.Presets.Count == 1 && run.Presets[0].Result is { } single)
            return DescribeResult(single);

        var summary = new StringBuilder();
        var totalMatched = 0;
        var applied = 0;
        var converted = 0;
        var writtenToType = 0;
        var unchanged = 0;
        var missingParameter = 0;
        var readOnly = 0;
        var failed = 0;

        foreach (var preset in run.Presets)
        {
            if (summary.Length > 0) summary.AppendLine();

            if (preset.Error is not null)
            {
                summary.Append($"«{preset.Name}»: ошибка — {preset.Error}");
                // A preset the engine refused produced no rows: count it as one error.
                failed++;
                continue;
            }

            if (preset.Result is not { } result) continue;

            summary.Append($"«{preset.Name}»: найдено {result.TotalMatched}, записано {result.AppliedCount}, " +
                           $"преобразовано {result.ConvertedCount}, в тип {result.WrittenToTypeCount}, " +
                           $"без изменений {result.UnchangedCount}, нет параметра {result.MissingParameterCount}, " +
                           $"только чтение {result.ReadOnlyCount}, ошибок {result.FailedCount}.");

            totalMatched += result.TotalMatched;
            applied += result.AppliedCount;
            converted += result.ConvertedCount;
            writtenToType += result.WrittenToTypeCount;
            unchanged += result.UnchangedCount;
            missingParameter += result.MissingParameterCount;
            readOnly += result.ReadOnlyCount;
            failed += result.FailedCount;
        }

        summary.AppendLine();
        summary.Append($"Итого: найдено {totalMatched}, записано {applied}, преобразовано {converted}, " +
                       $"в тип {writtenToType}, без изменений {unchanged}, нет параметра {missingParameter}, " +
                       $"только чтение {readOnly}, ошибок {failed}.");
        return summary.ToString();
    }

    /// <summary>The one-line summary of a single run, kept exactly as it was before batch mode.</summary>
    private static string DescribeResult(AssignmentResult result) =>
        $"Найдено: {result.TotalMatched}, исключено: {result.ExcludedCount}, " +
        $"записано: {result.AppliedCount}, преобразовано: {result.ConvertedCount}, " +
        $"в тип: {result.WrittenToTypeCount}, без изменений: {result.UnchangedCount}, " +
        $"нет параметра: {result.MissingParameterCount}, только чтение: {result.ReadOnlyCount}, " +
        $"ошибок: {result.FailedCount}.";

    /// <summary>Rows of one run may repeat an element, so only unique ids are selected.</summary>
    protected override ICollection<ElementId> GetExistingElementIds(
        Document document,
        IReadOnlyList<AssignmentResultRowViewModel> rows) =>
        rows.Select(row => row.ElementId)
            .Distinct()
            .Select(id => id.ToElementId())
            .Where(id => id.ToElement(document) is not null)
            .ToList();

    protected override void LogSelectionError(Exception exception) =>
        _logger.LogError(exception, "Failed to select the result elements in Revit.");
}
