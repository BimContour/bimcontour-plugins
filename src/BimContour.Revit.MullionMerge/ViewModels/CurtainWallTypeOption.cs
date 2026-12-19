using BimContour.Revit.MullionMerge.Core.Definitions;

namespace BimContour.Revit.MullionMerge.ViewModels;

/// <summary>One entry of the curtain-wall type picker.</summary>
public sealed class CurtainWallTypeOption
{
    public CurtainWallTypeOption(CurtainWallTypeInfo info)
    {
        Info = info;
    }

    public CurtainWallTypeInfo Info { get; }
    public long TypeId => Info.TypeId;
    public string Name => Info.Name;
    public int Count => Info.Count;
    public string DisplayName => Name + " — " + Count + " экз.";
}
