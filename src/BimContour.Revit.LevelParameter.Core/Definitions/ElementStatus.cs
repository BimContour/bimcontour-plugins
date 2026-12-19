namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     The outcome of applying the fill to one element.
/// </summary>
public enum ElementStatus
{
    /// <summary>The level value was written into the element's parameter.</summary>
    Applied,

    /// <summary>
    ///     The level value was converted from text with units (e.g. «2100 мм») and the converted
    ///     value was written into the element's parameter.
    /// </summary>
    Converted,

    /// <summary>The parameter already held the level value; nothing was changed.</summary>
    Unchanged,

    /// <summary>The element has no instance parameter with the configured name.</summary>
    MissingParameter,

    /// <summary>The parameter exists but is read-only.</summary>
    ReadOnly,

    /// <summary>The value does not fit the parameter's storage type or the write was rejected.</summary>
    Failed,

    /// <summary>
    ///     The element's geometry is unavailable (no bounding box and no insertion point), so its level
    ///     could not be determined; the model association is not used as a fallback. A legitimate skip
    ///     reason — the fill cannot place the element without geometry.
    /// </summary>
    UndeterminedLevel
}
