namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     The view reference shared by the planned rows of the view-creating services: the level key a
///     row belongs to and the view name the row plans. Opening the planned views only needs these two.
/// </summary>
public interface IViewPlanRow
{
    /// <summary>The level's stable key (its unique id).</summary>
    string Key { get; }

    /// <summary>The planned view's name.</summary>
    string ViewName { get; }
}
