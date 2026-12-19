namespace BimContour.Revit.LinkedElementFinder;

/// <summary>
///     Constants shared by the plugin's services and view models.
/// </summary>
public static class LinkedElementFinderConstants
{
    /// <summary>The module name: assembly name, data folder and log file base name.</summary>
    public const string PluginName = "LinkedElementFinder";

    /// <summary>The folder under the shared data root that holds <c>settings.json</c> and the log.</summary>
    public const string SettingsSubfolder = "LinkedElementFinder";

    /// <summary>The subfolder of <c>docs-for-user</c> that holds this plugin's help pages.</summary>
    public const string DocsFolder = "LinkedElementFinder";

    /// <summary>The internal-unit factor of one millimetre.</summary>
    public const double MillimetersToFeet = 1.0 / 304.8;

    /// <summary>The source key of the host document itself.</summary>
    public const string HostSourceKey = "host";

    /// <summary>The prefix of a linked model source key: <c>"link:" + link type id</c>.</summary>
    public const string LinkSourceKeyPrefix = "link:";

    /// <summary>The transaction name used for every write this plugin makes to the document.</summary>
    public const string TransactionName = "Поиск в связях";
}
