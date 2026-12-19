using System;

namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     One row of the form table: the form's stable key, the name read from the document and the
///     participation flag. The name is the value written into the target parameter and the name of
///     the form's check view.
/// </summary>
public sealed class FormPlanRow
{
    public FormPlanRow(string key, string name, bool isIncluded)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Form key is required", nameof(key))
            : key;
        Name = name ?? string.Empty;
        IsIncluded = isIncluded;
    }

    public string Key { get; }

    public string Name { get; }

    public bool IsIncluded { get; }
}
