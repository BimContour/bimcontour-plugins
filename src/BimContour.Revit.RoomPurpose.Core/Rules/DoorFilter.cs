using System;

namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     The door filter decision of a run: whether a door with the given filter parameter value is
///     processed under the configured mode.
/// </summary>
public static class DoorFilter
{
    /// <summary>
    ///     Whether the door passes the filter. <paramref name="parameterValue" /> is the door's
    ///     filter parameter value as text, or <see langword="null" /> when the door has no value.
    /// </summary>
    public static bool Passes(string? parameterValue, DoorFilterMode mode, string expectedValue)
    {
        switch (mode)
        {
            case DoorFilterMode.HasValue:
                return !string.IsNullOrWhiteSpace(parameterValue);
            case DoorFilterMode.Equals:
                return string.Equals(
                    parameterValue?.Trim() ?? string.Empty,
                    expectedValue?.Trim() ?? string.Empty,
                    StringComparison.Ordinal);
            default:
                return true;
        }
    }
}
