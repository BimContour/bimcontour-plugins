using System;

namespace BimContour.Revit.MullionMerge.Core.Geometry;

/// <summary>Serializable six-coordinate bounds of an element in the Revit model.</summary>
public sealed record BoxSnapshot(
    double MinX,
    double MinY,
    double MinZ,
    double MaxX,
    double MaxY,
    double MaxZ)
{
    public bool IsNear(BoxSnapshot other, double toleranceMm)
    {
        if (other is null) throw new ArgumentNullException(nameof(other));
        if (toleranceMm < 0) throw new ArgumentOutOfRangeException(nameof(toleranceMm));

        return Math.Abs(MinX - other.MinX) <= toleranceMm
            && Math.Abs(MinY - other.MinY) <= toleranceMm
            && Math.Abs(MinZ - other.MinZ) <= toleranceMm
            && Math.Abs(MaxX - other.MaxX) <= toleranceMm
            && Math.Abs(MaxY - other.MaxY) <= toleranceMm
            && Math.Abs(MaxZ - other.MaxZ) <= toleranceMm;
    }
}
