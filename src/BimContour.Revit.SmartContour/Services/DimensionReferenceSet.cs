using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Services;

/// <summary>
///     A vertical side face of a floor: its plan segment, the outward plan normal and the Revit
///     reference used by a dimension. The normal points across the face, so a face whose normal is
///     parallel to the chain direction is a valid linear-dimension reference.
/// </summary>
public sealed class DimensionFaceReference
{
    /// <summary>Creates a face reference.</summary>
    public DimensionFaceReference(long ownerId, PlanSegment segment, PlanPoint normal, Reference reference)
    {
        OwnerId = ownerId;
        Segment = segment;
        Normal = normal;
        Reference = reference ?? throw new ArgumentNullException(nameof(reference));
    }

    /// <summary>The floor id.</summary>
    public long OwnerId { get; }

    /// <summary>The plan segment of the face.</summary>
    public PlanSegment Segment { get; }

    /// <summary>The unit plan normal of the face.</summary>
    public PlanPoint Normal { get; }

    /// <summary>The Revit face reference.</summary>
    public Reference Reference { get; }
}

/// <summary>A grid axis visible on the view and its plan segment.</summary>
public sealed class DimensionAxisReference
{
    /// <summary>Creates an axis reference.</summary>
    public DimensionAxisReference(PlanSegment segment, Grid grid)
    {
        Segment = segment;
        Grid = grid ?? throw new ArgumentNullException(nameof(grid));
    }

    /// <summary>The plan segment of the grid line.</summary>
    public PlanSegment Segment { get; }

    /// <summary>The grid element, used for the axis anchor reference.</summary>
    public Grid Grid { get; }
}

/// <summary>The reference candidates of one dimension run: floor side faces and grid axes.</summary>
public sealed class DimensionReferenceSet
{
    /// <summary>Creates a reference set.</summary>
    public DimensionReferenceSet(
        IReadOnlyList<DimensionFaceReference> faces,
        IReadOnlyList<DimensionAxisReference> axes)
    {
        Faces = faces ?? throw new ArgumentNullException(nameof(faces));
        Axes = axes ?? throw new ArgumentNullException(nameof(axes));
    }

    /// <summary>The floor side faces.</summary>
    public IReadOnlyList<DimensionFaceReference> Faces { get; }

    /// <summary>The grid axes of the view.</summary>
    public IReadOnlyList<DimensionAxisReference> Axes { get; }
}
