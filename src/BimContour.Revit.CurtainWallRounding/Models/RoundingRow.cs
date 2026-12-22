namespace BimContour.Revit.CurtainWallRounding.Models;

/// <summary>
///     One curtain wall of a calculation: the lengths of the preview and the outcome of the last
///     run. The service fills and mutates the row; the table wraps it into a read-only view model.
/// </summary>
public sealed class RoundingRow
{
    /// <summary>Creates a row for one curtain wall.</summary>
    /// <param name="elementId">The Revit element id.</param>
    /// <param name="typeName">The curtain wall type name; empty when it cannot be read.</param>
    /// <param name="levelName">The base level name; empty when it cannot be read.</param>
    /// <param name="originalLengthMillimeters">The current length in millimetres.</param>
    /// <param name="targetLengthMillimeters">The target length in millimetres.</param>
    public RoundingRow(
        long elementId,
        string? typeName,
        string? levelName,
        double originalLengthMillimeters,
        double targetLengthMillimeters)
    {
        ElementId = elementId;
        TypeName = typeName ?? string.Empty;
        LevelName = levelName ?? string.Empty;
        OriginalLengthMillimeters = originalLengthMillimeters;
        TargetLengthMillimeters = targetLengthMillimeters;
    }

    /// <summary>The Revit element id.</summary>
    public long ElementId { get; }

    /// <summary>The curtain wall type name.</summary>
    public string TypeName { get; }

    /// <summary>The base level name.</summary>
    public string LevelName { get; }

    /// <summary>The length before rounding, in millimetres.</summary>
    public double OriginalLengthMillimeters { get; }

    /// <summary>The target length, in millimetres.</summary>
    public double TargetLengthMillimeters { get; }

    /// <summary>The signed change of the length, in millimetres.</summary>
    public double DeltaMillimeters => TargetLengthMillimeters - OriginalLengthMillimeters;

    /// <summary>The outcome or preview state of the row.</summary>
    public RoundingRowStatus Status { get; set; } = RoundingRowStatus.Planned;

    /// <summary>A short explanation of a skip or an error; empty otherwise.</summary>
    public string Detail { get; set; } = string.Empty;
}
