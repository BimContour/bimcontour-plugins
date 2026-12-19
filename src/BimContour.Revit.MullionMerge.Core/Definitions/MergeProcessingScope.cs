namespace BimContour.Revit.MullionMerge.Core.Definitions;

/// <summary>Which planned curtain-wall cases a run should process.</summary>
public enum MergeProcessingScope
{
    /// <summary>All matching walls regardless of removal direction or partial chains.</summary>
    All,

    /// <summary>Only whole-line cases where the removable panels are above the surviving glazing.</summary>
    TopOnly,

    /// <summary>Only whole-line cases where the removable panels are below the surviving glazing.</summary>
    BottomOnly,

    /// <summary>Partial left/right chains and mixed-direction cases that do not fit TopOnly or BottomOnly.</summary>
    Complex
}
