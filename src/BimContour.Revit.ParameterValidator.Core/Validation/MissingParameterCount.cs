namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     How many elements are missing one required parameter.
/// </summary>
/// <param name="ParameterName">The parameter name as it appears in the classifier table.</param>
/// <param name="Count">The number of elements with the parameter empty.</param>
public sealed record MissingParameterCount(string ParameterName, int Count);
