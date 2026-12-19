using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     The opening half of <see cref="ScheduleCreatorService" />: finding a schedule by the row's
///     name and making it the active view, so a position can be opened straight from the table —
///     whether the schedule was created by this run, an earlier one, or by hand.
/// </summary>
public sealed partial class ScheduleCreatorService
{
    /// <summary>
    ///     Finds the schedule with the row's name and makes it the active view. A name collision
    ///     between a regular schedule and a schedule template resolves in favour of the regular one.
    /// </summary>
    public ScheduleOpenOutcome OpenSchedule(UIDocument uiDocument, string scheduleName)
    {
        if (uiDocument is null) throw new ArgumentNullException(nameof(uiDocument));
        if (string.IsNullOrWhiteSpace(scheduleName))
            throw new ArgumentException("Имя спецификации не задано.", nameof(scheduleName));

        try
        {
            var schedule = FindSchedule(uiDocument.Document, scheduleName);
            if (schedule is null)
                return new ScheduleOpenOutcome(scheduleName, ScheduleOpenOutcomeStatus.Missing, string.Empty);

            uiDocument.RequestViewChange(schedule);
            _logger.LogInformation("CodeSchedules: открыта спецификация «{Name}».", schedule.Name);
            return new ScheduleOpenOutcome(scheduleName, ScheduleOpenOutcomeStatus.Opened, string.Empty);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CodeSchedules: не удалось открыть спецификацию «{Name}».", scheduleName);
            return new ScheduleOpenOutcome(scheduleName, ScheduleOpenOutcomeStatus.Failed, exception.Message);
        }
    }

    private static ViewSchedule? FindSchedule(Document document, string name)
    {
        ViewSchedule? template = null;
        foreach (var schedule in document.CollectElements().OfClass<ViewSchedule>().ToElements())
        {
            if (schedule is not ViewSchedule { IsTitleblockRevisionSchedule: false } regularSchedule) continue;
            if (!string.Equals(regularSchedule.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (!regularSchedule.IsTemplate) return regularSchedule;
            template ??= regularSchedule;
        }

        return template;
    }
}

/// <summary>How opening a schedule from the table ended.</summary>
public enum ScheduleOpenOutcomeStatus
{
    /// <summary>The schedule was made the active view.</summary>
    Opened,

    /// <summary>No schedule with the row's name exists in the document.</summary>
    Missing,

    /// <summary>The schedule could not be opened; <see cref="ScheduleOpenOutcome.Message" /> carries the reason.</summary>
    Failed
}

/// <summary>The outcome of opening one schedule from the «Спецификации кодов» table.</summary>
public sealed class ScheduleOpenOutcome
{
    /// <summary>
    ///     Creates the outcome.
    /// </summary>
    public ScheduleOpenOutcome(string name, ScheduleOpenOutcomeStatus status, string message)
    {
        Name = name.Trim();
        Status = status;
        Message = message ?? string.Empty;
    }

    /// <summary>The schedule name the row asked for.</summary>
    public string Name { get; }

    /// <summary>How the attempt ended.</summary>
    public ScheduleOpenOutcomeStatus Status { get; }

    /// <summary>The reason behind a problem status, or an empty string.</summary>
    public string Message { get; }
}
