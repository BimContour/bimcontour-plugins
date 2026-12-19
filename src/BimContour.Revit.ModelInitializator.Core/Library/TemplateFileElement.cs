namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     Distinguishes the kinds of elements a template file can bring into a model.
/// </summary>
public enum TemplateFileElementKind
{
    /// <summary>A view template.</summary>
    Template,

    /// <summary>A schedule (specification).</summary>
    Schedule,

    /// <summary>A regular view, recreated from its view template on load.</summary>
    View
}

/// <summary>
///     A portable description of one element found in a template file. Carries no Revit types, so it
///     can cross the Revit/UI thread boundary during the two-phase load (read on the Revit thread,
///     resolve name conflicts on the UI thread).
/// </summary>
public sealed class TemplateFileElement
{
    public TemplateFileElement(string name, TemplateFileElementKind kind)
    {
        Name = name;
        Kind = kind;
    }

    /// <summary>
    ///     The element's name in the template file (before sanitizing and conflict resolution).
    /// </summary>
    public string Name { get; }

    public TemplateFileElementKind Kind { get; }
}
