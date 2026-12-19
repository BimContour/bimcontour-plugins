using System;
using System.Linq;
using BimContour.Revit.CodeSchedules.Core.Naming;

namespace BimContour.Revit.CodeSchedules.Core.Schedules;

/// <summary>
///     Builds schedule names from a classifier code and its description:
///     <c>«05.01.02 Форшахта»</c>. The parts are joined with a space and sanitized for Revit.
/// </summary>
public static class ScheduleNamer
{
    /// <summary>
    ///     Builds the schedule name from the code and the description. Falls back to
    ///     <c>«Спецификация»</c> when both parts are empty.
    /// </summary>
    public static string Build(string? code, string description)
    {
        var parts = new[] { code, description }.Where(part => !string.IsNullOrWhiteSpace(part));
        return RevitNameSanitizer.Sanitize(string.Join(" ", parts));
    }
}
