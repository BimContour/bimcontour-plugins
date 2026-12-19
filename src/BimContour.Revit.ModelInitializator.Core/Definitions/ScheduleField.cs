using System;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     A single field of a schedule: a display name bound to a portable parameter reference.
/// </summary>
public sealed class ScheduleField
{
    /// <summary>
    ///     Creates the field. Fails fast on an empty name or a missing parameter.
    /// </summary>
    public ScheduleField(string name, ParameterKey parameter)
    {
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Field name is required", nameof(name))
            : name;
        Parameter = parameter ?? throw new ArgumentNullException(nameof(parameter));
    }

    public string Name { get; }

    public ParameterKey Parameter { get; }
}
