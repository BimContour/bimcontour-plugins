namespace BimContour.Revit.CurtainWallRounding.Models;

/// <summary>Which curtain walls a calculation scans.</summary>
public enum RoundingScope
{
    /// <summary>Every curtain wall of the active document.</summary>
    AllDocument,

    /// <summary>Only the curtain walls in the current model selection.</summary>
    SelectedOnly
}
