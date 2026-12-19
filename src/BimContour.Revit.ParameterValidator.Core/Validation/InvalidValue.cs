namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     A filled parameter whose value is absent from the allowed values of the classifier table.
/// </summary>
/// <param name="ParameterName">The parameter name as it appears in the classifier table.</param>
/// <param name="Value">The trimmed value read from the element.</param>
public sealed record InvalidValue(string ParameterName, string Value);
