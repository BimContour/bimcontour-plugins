using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     The opening half of <see cref="CheckViewService" />: activating the planned views one by one.
/// </summary>
public sealed partial class CheckViewService
{
    /// <summary>
    ///     Activates the rows' views one by one; the last activated view stays current. Rows whose
    ///     view does not exist are reported as missing.
    /// </summary>
    public IReadOnlyList<CheckViewOutcome> OpenViews(
        UIDocument uiDocument,
        IReadOnlyList<CheckViewSpec> rows,
        Action<ProgressReport>? progress = null)
    {
        if (uiDocument is null) throw new ArgumentNullException(nameof(uiDocument));
        if (rows is null) throw new ArgumentNullException(nameof(rows));

        var started = Stopwatch.StartNew();
        _logger.LogInformation("CodeSchedules: открытие проверочных видов начато — видов: {Count}.", rows.Count);

        var viewsByName = new Dictionary<string, View>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in uiDocument.Document.CollectElements().OfClass<View>().ToElements().Cast<View>())
        {
            if (!viewsByName.TryGetValue(view.Name, out var existing) || Rank(view) < Rank(existing))
                viewsByName[view.Name] = view;
        }

        if (rows.Count > 0)
            progress?.Invoke(new ProgressReport("Подготовка…", 0, rows.Count));

        var outcomes = new List<CheckViewOutcome>(rows.Count);
        var processed = 0;
        foreach (var row in rows)
        {
            processed++;

            if (!viewsByName.TryGetValue(row.ViewName, out var view))
            {
                outcomes.Add(new CheckViewOutcome(row.Key, CheckViewOutcomeStatus.Missing, string.Empty));
                ReportProgress(progress, processed, rows.Count);
                continue;
            }

            outcomes.Add(OpenView(uiDocument, row.Key, view));
            ReportProgress(progress, processed, rows.Count);
        }

        _logger.LogInformation(
            "CodeSchedules: открытие проверочных видов завершено за {Elapsed} мс — открыто: {Opened}, отсутствуют: {Missing}, ошибок: {Failed}.",
            started.ElapsedMilliseconds,
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Opened),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Missing),
            outcomes.Count(outcome => outcome.Status == CheckViewOutcomeStatus.Failed));

        return outcomes;
    }

    /// <summary>
    ///     The preference among same-named views: a check view is a regular 3D view, its template is
    ///     a 3D view template, and any other view type carrying the name is the last resort. A
    ///     schedule named like the check view must not win, or «Открыть» would activate it instead.
    /// </summary>
    private static int Rank(View view) => view switch
    {
        View3D { IsTemplate: false } => 0,
        View3D => 1,
        _ => 2
    };

    private CheckViewOutcome OpenView(UIDocument uiDocument, string key, View view)
    {
        try
        {
            uiDocument.RequestViewChange(view);
            return new CheckViewOutcome(key, CheckViewOutcomeStatus.Opened, string.Empty);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CodeSchedules: не удалось открыть вид «{ViewName}».", view.Name);
            return new CheckViewOutcome(key, CheckViewOutcomeStatus.Failed, exception.Message);
        }
    }
}
