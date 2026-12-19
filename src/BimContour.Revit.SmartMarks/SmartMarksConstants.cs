namespace BimContour.Revit.SmartMarks;

/// <summary>
///     Constants of the «Умные марки» module: the data folder, the help folder and the results table
///     column prefix.
/// </summary>
public static class SmartMarksConstants
{
    /// <summary>The plugin folder name under the shared data root and next to the module assembly.</summary>
    public const string PluginName = "SmartMarks";

    /// <summary>The help folder copied next to the module assembly (<c>docs-for-user\SmartMarks</c>).</summary>
    public const string DocsFolder = "SmartMarks";

    /// <summary>The prefix of the results table column-width keys in the plugin settings.</summary>
    public const string ResultsColumnPrefix = "SmartMarksResults";
}
