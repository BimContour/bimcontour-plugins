namespace BimContour.Revit.MullionMerge.Core.Definitions;

/// <summary>Type names and geometry tolerance of the curtain-bay merge rule.</summary>
public static class MergeDefaults
{
    public const string LowerPanelTypeName = "Demo_Panel_Glass_50";
    public const string MullionTypeName = "Demo_Mullion_Hidden_Top";
    public const string MullionTypeNameBottom = "Demo_Mullion_Hidden";
    public const string UpperPanelTypeNameB = "Demo_Panel_Insulated_235";
    public const string UpperPanelTypeNameA = "Demo_Panel_Insulated_180_235";
    public static readonly string[] LowerPanelTypePatterns = [LowerPanelTypeName];
    public static readonly string[] UpperPanelTypePatterns = [UpperPanelTypeNameB, UpperPanelTypeNameA];
    public static readonly string[] MullionTypePatterns = [MullionTypeName, MullionTypeNameBottom];
    public const bool DefaultAllowMultiBay = true;
    public const double GeometryToleranceMm = 1.0;
    public const double PanelAdjacencyGapMm = 25.0;
    public const string TransactionName = "MullionMerge: удаление импостов";
}
