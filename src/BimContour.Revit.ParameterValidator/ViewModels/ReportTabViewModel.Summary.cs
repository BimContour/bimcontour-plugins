using System;
using System.Collections.Generic;
using BimContour.Revit.ParameterValidator.Core.Validation;
using BimContour.Revit.ParameterValidator.Services;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     The summary line of the «Отчёт» tab and the progress adapter of the analysis run.
/// </summary>
public sealed partial class ReportTabViewModel
{
    private static string FormatSummary(ValidationRunResult result)
    {
        // The status counts live in the colored legend chips next to the button; the summary line
        // carries the run's totals only.
        return $"Проверено {result.Summary.Total} элементов, " +
               $"исключено {result.ExcludedCount}, предупреждений {result.Warnings.Count}.";
    }

    /// <summary>
    ///     Forwards the service's tuple progress to the progress window synchronously: the service
    ///     runs on the Revit thread, and <see cref="Progress{T}" /> would post the callbacks to a
    ///     blocked dispatcher.
    /// </summary>
    private sealed class ProgressReporter : IProgress<(int Done, int Total, string Phase)>
    {
        private readonly ProgressWindowService _progress;

        public ProgressReporter(ProgressWindowService progress) => _progress = progress;

        public void Report((int Done, int Total, string Phase) value) =>
            _progress.Report(value.Phase, value.Done, value.Total);
    }
}
