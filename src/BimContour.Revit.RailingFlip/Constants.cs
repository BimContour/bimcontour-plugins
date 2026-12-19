namespace BimContour.Revit.RailingFlip;

/// <summary>
///     Constants shared by the plugin's services and view models.
/// </summary>
public static class RailingFlipConstants
{
    /// <summary>The module name: assembly name, data folder and log file base name.</summary>
    public const string PluginName = "RailingFlip";

    /// <summary>The folder under the shared data root that holds <c>settings.json</c> and the log.</summary>
    public const string SettingsSubfolder = "RailingFlip";

    /// <summary>The subfolder of <c>docs-for-user</c> that holds this plugin's help pages.</summary>
    public const string DocsFolder = "RailingFlip";

    /// <summary>
    ///     The name of the single transaction that turns every selected railing's trajectory — one
    ///     undo step for the whole run.
    /// </summary>
    public const string FlipTransactionName = "RailingFlip: разворот траекторий ограждений на 180°";
}
