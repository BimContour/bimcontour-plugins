using System;

namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     One form's saved assignment: whether the form participates in the fill. The key is an opaque
///     stable identifier of the form (its UniqueId), never a name, so the assignment survives form
///     renames. The name written into the parameter is read from the document on every run, not
///     stored: the form's name in Revit is the single source of truth.
/// </summary>
public sealed class FormAssignment
{
    public FormAssignment(string key, bool isIncluded)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Form key is required", nameof(key))
            : key;
        IsIncluded = isIncluded;
    }

    public string Key { get; }

    public bool IsIncluded { get; }
}
