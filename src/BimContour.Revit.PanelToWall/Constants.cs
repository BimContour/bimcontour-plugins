namespace BimContour.Revit.PanelToWall;

/// <summary>
///     Constants shared by the plugin's services and view models.
/// </summary>
public static class PanelToWallConstants
{
    /// <summary>The module name: assembly name, data folder and log file base name.</summary>
    public const string PluginName = "PanelToWall";

    /// <summary>The folder under the shared data root that holds <c>settings.json</c> and the log.</summary>
    public const string SettingsSubfolder = "PanelToWall";

    /// <summary>The subfolder of <c>docs-for-user</c> that holds this plugin's help pages.</summary>
    public const string DocsFolder = "PanelToWall";

    /// <summary>The prefix of the per-curtain-wall transaction name; the host id is appended.</summary>
    public const string TransactionNamePrefix = "PanelToWall: нижний ряд витража → стена";

    /// <summary>The default target panel type (matching is case-insensitive).</summary>
    public const string DefaultTargetPanelTypeName = "ADSK_Минвата_240 мм";

    /// <summary>The default base wall type whose parameters and workset are inherited by the new wall type.</summary>
    public const string DefaultBaseWallTypeName = "УТЕПЛИТЕЛЬ ЗА ПАНЕЛЯМИ";

    /// <summary>
    ///     Single-layer wall types used when the configured base type does not exist in the document
    ///     (for example, the A model has no «УТЕПЛИТЕЛЬ ЗА ПАНЕЛЯМИ» but has the ADSK insulation wall).
    /// </summary>
    public static readonly string[] FallbackBaseWallTypeNames = { "ADSK_Наружная_Утеплитель_150" };

    /// <summary>The default prefix of the new wall type name; the thickness in mm is appended.</summary>
    public const string DefaultNewWallTypeNamePrefix = "УТЕПЛИТЕЛЬ ЗА ПАНЕЛЯМИ";

    /// <summary>The default IFC export class written to the new walls.</summary>
    public const string DefaultIfcExportAs = "IfcWall";

    /// <summary>The default maximum allowed gap between the bottom panel top and the lower U grid line, mm.</summary>
    public const double DefaultMaxPanelGapMm = 30.0;

    /// <summary>The default tolerance of the wall-panel start matching, mm.</summary>
    public const double DefaultAboveStartToleranceMm = 2.0;

    /// <summary>The default minimum height at which a mullion is treated as vertical, mm.</summary>
    public const double DefaultVerticalMullionThresholdMm = 60.0;

    /// <summary>The default tolerance of mullion ends to a row boundary, mm.</summary>
    public const double DefaultMullionBoundaryToleranceMm = 2.0;

    /// <summary>
    ///     Whether group instances that contain the processed curtain walls are ungrouped before the
    ///     replacement. Revit forbids editing group instances outside group edit mode; ungrouping is
    ///     irreversible and is enabled by default because the resulting walls replace grouped geometry.
    /// </summary>
    public const bool DefaultUngroupGroups = true;

    /// <summary>
    ///     Splits the fallback base wall type names typed by the user. Both «;» and «,» are accepted;
    ///     an empty field means no fallback.
    /// </summary>
    public static IReadOnlyList<string> ParseBaseWallTypeFallbackNames(string? text)
    {
        if (text is null || text.Trim().Length == 0) return Array.Empty<string>();

        return text.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(name => name.Trim())
            .Where(name => name.Length > 0)
            .ToList();
    }
}
