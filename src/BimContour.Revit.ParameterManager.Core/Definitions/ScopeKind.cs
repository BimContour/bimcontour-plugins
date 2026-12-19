namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     Where the operation takes its elements from.
/// </summary>
public enum ScopeKind
{
    /// <summary>Every model instance in the document.</summary>
    AllInProject,

    /// <summary>Elements visible in the active view.</summary>
    ActiveView,

    /// <summary>Elements matched by a named <c>ParameterFilterElement</c>.</summary>
    ByFilter
}
