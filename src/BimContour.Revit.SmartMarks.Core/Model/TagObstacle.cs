using System;
using BimContour.Revit.SmartMarks.Core.Geometry;

namespace BimContour.Revit.SmartMarks.Core.Model;

/// <summary>
///     A visible element on the view, reduced to its conservative plan rectangle. The planner never
///     touches the Revit API; it only needs to know which rectangles a tag must not cover.
/// </summary>
public sealed class TagObstacle
{
    /// <summary>Creates an obstacle.</summary>
    public TagObstacle(long elementId, string category, PlanRect bounds, bool isForced = false)
    {
        ElementId = elementId;
        Category = category ?? string.Empty;
        Bounds = bounds;
        IsForced = isForced;
    }

    /// <summary>The Revit element id.</summary>
    public long ElementId { get; }

    /// <summary>The category name, used in the run log only.</summary>
    public string Category { get; }

    /// <summary>The element's view bounding box in the plan, mm.</summary>
    public PlanRect Bounds { get; }

    /// <summary>
    ///     True for categories that are obstacles even when hidden on the view (furniture, plumbing
    ///     fixtures): the tag must not be placed over them even if they are not drawn.
    /// </summary>
    public bool IsForced { get; }
}
