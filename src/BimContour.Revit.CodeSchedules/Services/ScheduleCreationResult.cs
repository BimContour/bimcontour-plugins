using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>How a schedule creation attempt ended.</summary>
public enum ScheduleOutcomeStatus
{
    /// <summary>The schedule was created.</summary>
    Created,

    /// <summary>A schedule with the same name already exists and skipping is enabled.</summary>
    Skipped,

    /// <summary>The schedule could not be created.</summary>
    Failed
}

/// <summary>
///     The outcome of one schedule creation attempt.
/// </summary>
public sealed class ScheduleOutcome
{
    /// <summary>
    ///     Creates the outcome.
    /// </summary>
    /// <param name="name">The schedule name the request asked for.</param>
    /// <param name="status">How the attempt ended.</param>
    /// <param name="message">The human-readable detail.</param>
    /// <param name="createdName">
    ///     The name the schedule was actually created with: it differs from <paramref name="name" />
    ///     when the requested name was taken and skipping is disabled. <see langword="null" /> when no
    ///     schedule was created.
    /// </param>
    public ScheduleOutcome(string name, ScheduleOutcomeStatus status, string message, string? createdName = null)
    {
        Name = string.IsNullOrWhiteSpace(name) ? "—" : name.Trim();
        Status = status;
        Message = message ?? string.Empty;
        CreatedName = status == ScheduleOutcomeStatus.Created && !string.IsNullOrWhiteSpace(createdName)
            ? createdName!.Trim()
            : null;
    }

    /// <summary>
    ///     The schedule name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     The name the schedule was actually created with, or <see langword="null" /> when no
    ///     schedule was created. A taken requested name gets a numeric-suffix copy, so «Открыть» must
    ///     look the created schedule up by this name.
    /// </summary>
    public string? CreatedName { get; }

    /// <summary>
    ///     How the attempt ended.
    /// </summary>
    public ScheduleOutcomeStatus Status { get; }

    /// <summary>
    ///     The human-readable detail: skipped fields, missing categories or the error.
    /// </summary>
    public string Message { get; }
}

/// <summary>
///     The result of a creation run: one outcome per requested schedule plus the counters.
/// </summary>
public sealed class ScheduleCreationResult
{
    /// <summary>
    ///     Creates the result.
    /// </summary>
    public ScheduleCreationResult(IReadOnlyList<ScheduleOutcome> outcomes)
    {
        Outcomes = outcomes?.ToList() ?? throw new ArgumentNullException(nameof(outcomes));
    }

    /// <summary>
    ///     One outcome per requested schedule, in request order.
    /// </summary>
    public IReadOnlyList<ScheduleOutcome> Outcomes { get; }

    /// <summary>
    ///     The number of created schedules.
    /// </summary>
    public int CreatedCount => Outcomes.Count(outcome => outcome.Status == ScheduleOutcomeStatus.Created);

    /// <summary>
    ///     The number of schedules skipped because they already exist.
    /// </summary>
    public int SkippedCount => Outcomes.Count(outcome => outcome.Status == ScheduleOutcomeStatus.Skipped);

    /// <summary>
    ///     The number of failed creation attempts.
    /// </summary>
    public int FailedCount => Outcomes.Count(outcome => outcome.Status == ScheduleOutcomeStatus.Failed);
}
