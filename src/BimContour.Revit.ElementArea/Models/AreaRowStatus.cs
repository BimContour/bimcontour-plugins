namespace BimContour.Revit.ElementArea.Models;

/// <summary>
///     The outcome of the area calculation and the write for one element row. The UI resolves each
///     value to its localized status text; the enum itself carries no user-facing strings.
/// </summary>
public enum AreaRowStatus
{
    /// <summary>The area is computed, the parameter is writable and its current value differs — the row awaits the write.</summary>
    Calculated,

    /// <summary>The element has no readable geometry, so there is no area to write.</summary>
    NoArea,

    /// <summary>The parameter does not exist on the element and creating it is switched off.</summary>
    NoParameter,

    /// <summary>The parameter already holds the computed area within the write tolerance.</summary>
    Unchanged,

    /// <summary>The parameter exists but is read-only (for example the built-in «Площадь» of the category).</summary>
    ReadOnly,

    /// <summary>The parameter exists but its data type is not «Площадь», so an area cannot be written into it.</summary>
    WrongParameterType,

    /// <summary>The area was written into the parameter.</summary>
    Written,

    /// <summary>The write of this row failed: the element is gone, the parameter rejected the value, or the transaction rolled back.</summary>
    WriteError,

    /// <summary>The row belongs to a workset that is not owned by the current user, so it cannot be written.</summary>
    WorksetNotEditable
}
