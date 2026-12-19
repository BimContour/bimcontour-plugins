namespace BimContour.Revit.Tep;

/// <summary>
///     Constants of the «ТЭП» module: the data folder name, the help folder and the column-width
///     prefixes of the plugin tables.
/// </summary>
public static class TepConstants
{
    /// <summary>The plugin folder name under the shared data root and next to the module assembly's docs.</summary>
    public const string PluginName = "Tep";

    /// <summary>The name of the help folder copied next to the module assembly (<c>docs-for-user\Tep</c>).</summary>
    public const string DocsFolder = "Tep";

    /// <summary>The prefix of the positions table column-width keys in the plugin settings.</summary>
    public const string PositionsColumnPrefix = "TepPositions";

    /// <summary>The prefix of the sources table column-width keys in the plugin settings.</summary>
    public const string SourcesColumnPrefix = "TepSources";

    /// <summary>The prefix of the check-element counts table column-width keys in the plugin settings.</summary>
    public const string ResultsColumnPrefix = "TepResults";

    /// <summary>The prefix of the operation-messages table column-width keys in the plugin settings.</summary>
    public const string ResultMessagesColumnPrefix = "TepResultMessages";

    /// <summary>
    ///     The user workset the plugin creates its check elements (perimeter walls, floor volumes,
    ///     demonstration floors) in, so they can be hidden or removed apart from the user's own worksets.
    /// </summary>
    public const string CheckWorksetName = "ТЭП";
}
