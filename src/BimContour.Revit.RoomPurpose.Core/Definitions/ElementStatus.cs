namespace BimContour.Revit.RoomPurpose.Core.Definitions;

/// <summary>
///     The outcome of applying the fill to one element.
/// </summary>
public enum ElementStatus
{
    /// <summary>The resolved value was written into the element's target parameter.</summary>
    Applied,

    /// <summary>The parameter already held the resolved value; nothing was changed.</summary>
    Unchanged,

    /// <summary>The element has no instance parameter with the configured target name.</summary>
    MissingParameter,

    /// <summary>The target parameter exists but is read-only.</summary>
    ReadOnly,

    /// <summary>The value does not fit the parameter's storage type or the write was rejected.</summary>
    Failed
}
