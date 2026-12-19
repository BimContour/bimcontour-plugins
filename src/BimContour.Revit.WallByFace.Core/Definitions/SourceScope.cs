namespace BimContour.Revit.WallByFace.Core.Definitions;

/// <summary>The scope the source walls are collected from.</summary>
public enum SourceScope
{
    /// <summary>All walls of the document.</summary>
    Project = 0,

    /// <summary>Only the walls visible in the active view.</summary>
    ActiveView = 1
}
