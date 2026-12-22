using BimContour.Revit.CurtainWallRounding.Core.Rounding;

namespace BimContour.Revit.CurtainWallRounding.Core.Planning;

/// <summary>The planned rounding of one curtain wall: source length, target and decision.</summary>
public sealed class RoundingPlanRow
{
    /// <summary>Creates a planned row.</summary>
    /// <param name="elementId">The Revit element id.</param>
    /// <param name="typeName">The curtain wall type name.</param>
    /// <param name="levelName">The base level name.</param>
    /// <param name="originalLengthMillimeters">The current length in millimetres.</param>
    /// <param name="targetLengthMillimeters">The target length in millimetres; equal to the source for a skipped row.</param>
    /// <param name="action">The rounding decision.</param>
    /// <param name="skipReason">The reason for a skipped row; <see cref="RoundingSkipReason.None" /> otherwise.</param>
    public RoundingPlanRow(
        long elementId,
        string typeName,
        string levelName,
        double originalLengthMillimeters,
        double targetLengthMillimeters,
        RoundingAction action,
        RoundingSkipReason skipReason = RoundingSkipReason.None)
    {
        ElementId = elementId;
        TypeName = typeName;
        LevelName = levelName;
        OriginalLengthMillimeters = originalLengthMillimeters;
        TargetLengthMillimeters = targetLengthMillimeters;
        Action = action;
        SkipReason = skipReason;
    }

    /// <summary>The Revit element id.</summary>
    public long ElementId { get; }

    /// <summary>The curtain wall type name.</summary>
    public string TypeName { get; }

    /// <summary>The base level name.</summary>
    public string LevelName { get; }

    /// <summary>The length before rounding, in millimetres.</summary>
    public double OriginalLengthMillimeters { get; }

    /// <summary>The length the wall should get, in millimetres.</summary>
    public double TargetLengthMillimeters { get; }

    /// <summary>The signed change of the length, in millimetres.</summary>
    public double DeltaMillimeters => TargetLengthMillimeters - OriginalLengthMillimeters;

    /// <summary>The rounding decision.</summary>
    public RoundingAction Action { get; }

    /// <summary>The reason the wall is skipped.</summary>
    public RoundingSkipReason SkipReason { get; }
}
