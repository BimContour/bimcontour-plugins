namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     The validation outcome of one element, ordered by the report priority: a code problem
///     outranks a missing required parameter, which outranks an invalid value.
/// </summary>
public enum ValidationStatus
{
    /// <summary>The code is valid, every required parameter is filled and every listed value is allowed.</summary>
    Ok,

    /// <summary>The element category has no code parameter, so the element is outside the validation.</summary>
    NotParticipating,

    /// <summary>
    ///     The element has the code parameter but it is not filled in (and the category has no
    ///     code-less rows, which are validated by their category rules instead).
    /// </summary>
    MissingCode,

    /// <summary>
    ///     The code is filled but is not a code of a classifier table row of the element's category and is
    ///     not a configured placeholder code: the table maps the code to other categories only, or
    ///     does not list it at all.
    /// </summary>
    InvalidCode,

    /// <summary>The code is valid, but at least one required parameter of the code is not filled.</summary>
    MissingRequired,

    /// <summary>A filled parameter holds a value outside the allowed values of the classifier table.</summary>
    InvalidValue
}
