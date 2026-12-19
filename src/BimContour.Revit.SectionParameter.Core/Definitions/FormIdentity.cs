using System;

namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     One form element of the document, as the planning sees it: its stable key (UniqueId) and the
///     name read from the document — the form's family name, «Форма &lt;Id&gt;» when it is empty.
/// </summary>
public sealed class FormIdentity
{
    public FormIdentity(string key, string name)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Form key is required", nameof(key))
            : key;
        Name = name ?? string.Empty;
    }

    public string Key { get; }

    public string Name { get; }
}
