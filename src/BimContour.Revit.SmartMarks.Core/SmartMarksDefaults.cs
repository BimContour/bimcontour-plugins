namespace BimContour.Revit.SmartMarks.Core;

/// <summary>
///     Defaults shared by the plugin settings, the planner and the user documentation. Every distance is
///     in millimetres; the Revit layer converts to feet at the API boundary.
/// </summary>
public static class SmartMarksDefaults
{
    /// <summary>The preferred gap between a tag and a wall.</summary>
    public const double DesiredClearanceMillimeters = 100.0;

    /// <summary>The obstacle margin: a tag must stay this far from a visible element.</summary>
    public const double ObstacleMarginMillimeters = 50.0;

    /// <summary>The minimum gap between two tag heads.</summary>
    public const double TagMarginMillimeters = 100.0;

    /// <summary>The minimum step of the candidate grid.</summary>
    public const double GridStepMillimeters = 50.0;

    /// <summary>The leader end inset from the room boundary.</summary>
    public const double LeaderInsetMillimeters = 50.0;

    /// <summary>The initial outside offset for an outside tag.</summary>
    public const double OutsideOffsetMillimeters = 300.0;

    /// <summary>The default window width.</summary>
    public const double WindowWidth = 1280.0;

    /// <summary>The default window height.</summary>
    public const double WindowHeight = 760.0;

    /// <summary>The undo step name of a placement run.</summary>
    public const string TransactionName = "SmartMarks: умная расстановка марок";
}
