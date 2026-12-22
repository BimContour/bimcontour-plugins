namespace BimContour.Revit.CurtainWallRounding;

/// <summary>Constants shared by the plugin's services, views and view models.</summary>
public static class CurtainWallRoundingConstants
{
    /// <summary>The module name: assembly name, data folder and log file base name.</summary>
    public const string PluginName = "CurtainWallRounding";

    /// <summary>The folder under the shared data root that holds <c>settings.json</c> and the log.</summary>
    public const string SettingsSubfolder = "CurtainWallRounding";

    /// <summary>The subfolder of <c>docs-for-user</c> that holds this plugin's help pages.</summary>
    public const string DocsFolder = "CurtainWallRounding";

    /// <summary>The prefix of the results table column-width keys in <c>settings.json</c>.</summary>
    public const string ResultsColumnPrefix = "Results";

    /// <summary>The single undoable operation name of the rounding run.</summary>
    public const string TransactionName = "CurtainWallRounding: округление длины витражей";
}
