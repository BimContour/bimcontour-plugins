namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     The outcome of applying the fill to one element.
/// </summary>
public enum ElementStatus
{
    /// <summary>The form name was written into the element's parameter.</summary>
    Applied,

    /// <summary>
    ///     The form name was converted (a numeric name into an integer parameter) and the converted
    ///     value was written into the element's parameter.
    /// </summary>
    Converted,

    /// <summary>The parameter already held the form name; nothing was changed.</summary>
    Unchanged,

    /// <summary>The element has no instance parameter with the configured name.</summary>
    MissingParameter,

    /// <summary>The parameter exists but is read-only.</summary>
    ReadOnly,

    /// <summary>The value does not fit the parameter's storage type or the write was rejected.</summary>
    Failed
}
