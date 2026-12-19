namespace BimContour.Revit.FilterAssigner.Core.Definitions;

/// <summary>
///     The outcome of writing one constant value to one element parameter.
/// </summary>
public enum AssignmentStatus
{
    /// <summary>The value was written to the element instance.</summary>
    Applied,

    /// <summary>The value was converted to the parameter's storage type and written.</summary>
    Converted,

    /// <summary>The parameter already held the value; nothing was written.</summary>
    Unchanged,

    /// <summary>The value was written to the element type, shared by all instances of that type.</summary>
    WrittenToType,

    /// <summary>The element has no parameter with the target name.</summary>
    MissingParameter,

    /// <summary>The parameter exists but is read-only.</summary>
    ReadOnly,

    /// <summary>The write failed, for example because the value could not be converted.</summary>
    Failed
}
