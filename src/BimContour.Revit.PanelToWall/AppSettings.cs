using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.PanelToWall;

/// <summary>
///     The user settings of the module, persisted by the shared UI toolkit: window size/state,
///     column widths and the two type names the row replacement is built around.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // Шесть колонок таблицы должны помещаться в стартовую ширину окна без горизонтальной прокрутки.
        WindowWidth = 1100;
    }

    /// <summary>
    ///     The panel type the plugin is allowed to remove from the bottom row (for example
    ///     <c>ADSK_Минвата_240 мм</c>). A row that contains panels of any other type is skipped.
    /// </summary>
    public string TargetPanelTypeName { get; set; } = PanelToWallConstants.DefaultTargetPanelTypeName;

    /// <summary>
    ///     The single-layer wall type that is duplicated for the replacement wall: its parameters,
    ///     workset and classifier are inherited, while the layer width and material are replaced with
    ///     those of the panel type. When the type is missing, the fallback insulation type is used.
    /// </summary>
    public string BaseWallTypeName { get; set; } = PanelToWallConstants.DefaultBaseWallTypeName;

    /// <summary>
    ///     The prefix of the new wall type name; the panel thickness in mm is appended
    ///     (<c>УТЕПЛИТЕЛЬ ЗА ПАНЕЛЯМИ_240</c> by default). Kept separate from the base type so the
    ///     fallback base type does not change the resulting type name.
    /// </summary>
    public string NewWallTypeNamePrefix { get; set; } = PanelToWallConstants.DefaultNewWallTypeNamePrefix;

    /// <summary>
    ///     Fallback base wall type names separated by «;» (default
    ///     <c>ADSK_Наружная_Утеплитель_150</c>). They are tried in order when the primary base type is
    ///     missing in the document.
    /// </summary>
    public string BaseWallTypeFallbackNames { get; set; } = string.Join("; ", PanelToWallConstants.FallbackBaseWallTypeNames);

    /// <summary>The IFC export class written to the new walls when the parameter exists.</summary>
    public string IfcExportAs { get; set; } = PanelToWallConstants.DefaultIfcExportAs;

    /// <summary>The maximum allowed gap between the bottom panel top and the lower U grid line, mm.</summary>
    public double MaxPanelGapMm { get; set; } = PanelToWallConstants.DefaultMaxPanelGapMm;

    /// <summary>The tolerance of matching the wall-panel start to the lower U grid line, mm.</summary>
    public double AboveStartToleranceMm { get; set; } = PanelToWallConstants.DefaultAboveStartToleranceMm;

    /// <summary>A mullion with a taller Z extent than this is treated as vertical, mm.</summary>
    public double VerticalMullionThresholdMm { get; set; } = PanelToWallConstants.DefaultVerticalMullionThresholdMm;

    /// <summary>The tolerance of mullion ends to the row boundaries, mm.</summary>
    public double MullionBoundaryToleranceMm { get; set; } = PanelToWallConstants.DefaultMullionBoundaryToleranceMm;

    /// <summary>
    ///     Whether group instances containing the processed curtain walls and their elements are
    ///     ungrouped before the replacement. Revit does not allow editing group instances outside
    ///     group edit mode; ungrouping is irreversible. When off, grouped rows are skipped.
    /// </summary>
    public bool UngroupGroups { get; set; } = PanelToWallConstants.DefaultUngroupGroups;
}
