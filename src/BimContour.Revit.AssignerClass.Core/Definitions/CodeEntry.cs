using System;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>
///     One classifier code and its human-readable title. The flat list of entries is the source of
///     truth for the working set; the tree and the AI context are derived from it.
/// </summary>
public sealed class CodeEntry
{
    /// <summary>Creates an entry. The title may be empty when the classifier has none.</summary>
    public CodeEntry(string code, string? title = null)
    {
        Code = code ?? throw new ArgumentNullException(nameof(code));
        Title = title;
    }

    /// <summary>The dotted classifier code, for example <c>21.02.01</c>.</summary>
    public string Code { get; }

    /// <summary>The code's title, or <see langword="null" /> when the classifier has none.</summary>
    public string? Title { get; }
}
