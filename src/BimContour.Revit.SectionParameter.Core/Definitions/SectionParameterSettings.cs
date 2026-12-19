using System;
using System.Collections.Generic;

namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     The plugin settings for one document: the target parameter the section value is written to
///     and the per-form participation flags. Persisted inside the document itself, so every
///     document carries its own settings.
/// </summary>
public sealed class SectionParameterSettings
{
    public SectionParameterSettings(
        string targetParameterName,
        IReadOnlyList<FormAssignment> formAssignments)
    {
        TargetParameterName = targetParameterName ?? string.Empty;
        FormAssignments = formAssignments ?? throw new ArgumentNullException(nameof(formAssignments));
    }

    public string TargetParameterName { get; }

    public IReadOnlyList<FormAssignment> FormAssignments { get; }
}
