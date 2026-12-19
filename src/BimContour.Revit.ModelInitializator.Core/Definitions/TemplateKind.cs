namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     Distinguishes the kinds of templates a library can store.
/// </summary>
public enum TemplateKind
{
    /// <summary>A schedule (specification).</summary>
    Schedule,

    /// <summary>A 2D drafting view reference (stored as its view template).</summary>
    View,

    /// <summary>A regular view reference (stored as its view template).</summary>
    ViewTemplate
}
