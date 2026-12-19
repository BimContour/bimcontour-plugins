namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     Comparison operator of a schedule filter. Mirrors the subset of
///     <c>Autodesk.Revit.DB.ScheduleFilterType</c> that the initializer supports.
/// </summary>
public enum FilterOperator
{
    Equal,
    NotEqual,
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,
    Contains,
    NotContains,
    BeginsWith,
    NotBeginsWith,
    EndsWith,
    NotEndsWith,
    HasValue,
    HasNoValue
}
