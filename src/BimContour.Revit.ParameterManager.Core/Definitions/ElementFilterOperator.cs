namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     A comparison operator of an element filter rule. Mirrors the string filter evaluators Revit
///     exposes, so a rule compiles to a <c>FilterStringRule</c> without losing information.
/// </summary>
public enum ElementFilterOperator
{
    Contains,
    NotContains,
    Equals,
    BeginsWith,
    EndsWith
}
