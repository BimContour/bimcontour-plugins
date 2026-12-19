using System;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>
///     The AI context of one classifier position: what the code means. The position carries no
///     model categories — the AI classifies every collected type against the full working set, and
///     the code itself is written to a type parameter, so a category restriction is not part of the
///     contract anymore.
/// </summary>
public sealed class ClassifierPosition
{
    public ClassifierPosition(string code, string? description, string? title = null)
    {
        Code = code ?? throw new ArgumentNullException(nameof(code));
        Description = description;
        Title = title;
    }

    /// <summary>The classifier code this position describes.</summary>
    public string Code { get; }

    /// <summary>The description passed to the AI; <see langword="null" /> when the position is empty.</summary>
    public string? Description { get; }

    /// <summary>
    ///     The code's human-readable title from the source catalog, for example «Substructure»;
    ///     <see langword="null" /> when the source had none. The title reaches the AI prompt.
    /// </summary>
    public string? Title { get; }
}
