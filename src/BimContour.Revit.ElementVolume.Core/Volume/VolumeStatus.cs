namespace BimContour.Revit.ElementVolume.Core.Volume;

/// <summary>
///     The outcome of the volume calculation and the write for one element row. The UI resolves each
///     value to its localized status text; the enum itself carries no user-facing strings.
/// </summary>
public enum VolumeStatus
{
    /// <summary>The volume is computed, the parameter is writable and its current value differs — the row awaits the write.</summary>
    Calculated,

    /// <summary>The element has no material volumes to sum, or every material is excluded as finishing.</summary>
    NoVolume,

    /// <summary>The parameter does not exist on the element and creating it is switched off.</summary>
    NoParameter,

    /// <summary>The parameter already holds the computed volume within the write tolerance.</summary>
    Unchanged,

    /// <summary>The parameter exists but is read-only (for example the built-in «Объем»).</summary>
    ReadOnly,

    /// <summary>The parameter exists but its data type is not «Объём», so a volume cannot be written into it.</summary>
    WrongParameterType,

    /// <summary>The volume was written into the parameter.</summary>
    Written,

    /// <summary>The write of this row failed: the element is gone, the parameter rejected the value, or the transaction rolled back.</summary>
    WriteError,

    /// <summary>The row belongs to a workset that is not owned by the current user, so it cannot be written.</summary>
    WorksetNotEditable
}
