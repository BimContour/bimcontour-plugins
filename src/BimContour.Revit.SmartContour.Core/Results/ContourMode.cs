namespace BimContour.Revit.SmartContour.Core.Results;

/// <summary>The tool that produced a result.</summary>
public enum ContourMode
{
    /// <summary>The rectilinear crop contour of the active view.</summary>
    ViewCrop,

    /// <summary>The union contour of the selected or level floors.</summary>
    FloorUnion
}

/// <summary>The role of one result row.</summary>
public enum ContourRowKind
{
    /// <summary>An outer perimeter line.</summary>
    Perimeter,

    /// <summary>An opening line.</summary>
    Hole,

    /// <summary>A covered inner edge.</summary>
    InnerEdge
}
