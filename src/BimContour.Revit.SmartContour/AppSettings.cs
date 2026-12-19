using BimContour.Revit.SmartContour.Core;
using BimContour.Revit.SmartContour.Core.Dimensions;
using BimContour.Revit.SmartContour.Core.Settings;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.SmartContour;

/// <summary>
///     User settings of «Умные контуры»: the window geometry and column widths come from
///     <see cref="UiSettings" />, the crop and union tool options are added here. Persisted as
///     <c>settings.json</c> in the plugin's data folder.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        WindowWidth = 1280;
        WindowHeight = 760;
    }

    /// <summary>Outward offset of the crop contour, mm.</summary>
    public double CropPaddingMillimeters { get; set; } = SmartContourDefaults.CropPaddingMillimeters;

    /// <summary>Face merge tolerance of the crop contour, mm.</summary>
    public double CropMergeToleranceMillimeters { get; set; } = SmartContourDefaults.CropMergeToleranceMillimeters;

    /// <summary>Minimum edge length of the crop contour, mm.</summary>
    public double CropMinEdgeMillimeters { get; set; } = SmartContourDefaults.CropMinEdgeMillimeters;

    /// <summary>Include room footprints in the crop contour.</summary>
    public bool CropIncludeRooms { get; set; } = true;

    /// <summary>Use only the selected elements for the crop contour.</summary>
    public bool CropSelectedOnly { get; set; }

    /// <summary>Keep the floor openings in the union contour.</summary>
    public bool UnionIncludeHoles { get; set; } = true;

    /// <summary>Draw the covered inner edges of the union contour.</summary>
    public bool UnionShowInnerEdges { get; set; }

    /// <summary>Create detail lines on the active view after the union contour is built.</summary>
    public bool UnionCreateLines { get; set; } = true;

    /// <summary>Delete the previous run's contour lines before drawing the new ones.</summary>
    public bool UnionRemovePreviousLines { get; set; } = true;

    /// <summary>Distance of a dimension chain line from the contour, mm.</summary>
    public double DimensionChainOffsetMillimeters { get; set; } = 1000.0;

    /// <summary>Build one dimension chain per facade, regardless of the length limit.</summary>
    public bool DimensionOneChainPerFacade { get; set; } = true;

    /// <summary>The chain length limit when <see cref="DimensionOneChainPerFacade" /> is off, mm.</summary>
    public double DimensionChainMaxLengthMillimeters { get; set; } = 10_000.0;

    /// <summary>Maximum short jog leg absorbed by a dimension chain, mm.</summary>
    public double DimensionJogMaxLengthMillimeters { get; set; } = 1500.0;

    /// <summary>Use grid axes as dimension chain anchors.</summary>
    public bool DimensionUseAxisAnchors { get; set; } = true;

    /// <summary>Creates the crop options from the current settings.</summary>
    public CropContourOptions ToCropOptions() => new()
    {
        PaddingMillimeters = CropPaddingMillimeters,
        MergeToleranceMillimeters = CropMergeToleranceMillimeters,
        MinEdgeMillimeters = CropMinEdgeMillimeters,
        IncludeRooms = CropIncludeRooms,
        SelectedOnly = CropSelectedOnly
    };

    /// <summary>Creates the union options from the current settings.</summary>
    public UnionContourOptions ToUnionOptions() => new()
    {
        IncludeHoles = UnionIncludeHoles,
        ShowInnerEdges = UnionShowInnerEdges,
        CreateLines = UnionCreateLines,
        RemovePreviousLines = UnionRemovePreviousLines
    };

    /// <summary>Creates the dimension chain options from the current settings.</summary>
    public DimensionChainOptions ToDimensionOptions() => new()
    {
        ChainOffsetMillimeters = DimensionChainOffsetMillimeters,
        OneChainPerFacade = DimensionOneChainPerFacade,
        ChainMaxLengthMillimeters = DimensionChainMaxLengthMillimeters,
        JogMaxLengthMillimeters = DimensionJogMaxLengthMillimeters,
        UseAxisAnchors = DimensionUseAxisAnchors
    };
}
