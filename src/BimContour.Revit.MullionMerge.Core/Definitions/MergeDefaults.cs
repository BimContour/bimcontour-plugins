namespace BimContour.Revit.MullionMerge.Core.Definitions;

/// <summary>Type names and geometry tolerance of the curtain-bay merge rule.</summary>
public static class MergeDefaults
{
    public const string LowerPanelTypeName = "V2_Остекление_Витража_50";
    public const string MullionTypeName = "MOLD_235х50_Скрытый импост_Верх";
    public const string MullionTypeNameBottom = "MOLD_235х50_Скрытый импост";
    public const string UpperPanelTypeNameB = "V2_Остекление_Витража+Заполнение минватой_235";
    public const string UpperPanelTypeNameA = "V2_Остекление Витража_30_Воздух_25_Заполнение минватой_180_235";
    public static readonly string[] LowerPanelTypePatterns = [LowerPanelTypeName];
    public static readonly string[] UpperPanelTypePatterns = [UpperPanelTypeNameB, UpperPanelTypeNameA];
    public static readonly string[] MullionTypePatterns = [MullionTypeName, MullionTypeNameBottom];
    public const bool DefaultAllowMultiBay = true;
    public const double GeometryToleranceMm = 1.0;
    public const double PanelAdjacencyGapMm = 25.0;
    public const string TransactionName = "MullionMerge: удаление импостов";
}
