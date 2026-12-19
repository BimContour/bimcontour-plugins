namespace BimContour.Revit.StubCode;

/// <summary>
///     Constants of the «Элементы без геометрии» module.
/// </summary>
public static class StubCodeConstants
{
    /// <summary>The plugin folder name under the shared data root and next to the module assembly's docs.</summary>
    public const string PluginName = "StubCode";

    /// <summary>The name of the help folder copied next to the module assembly (<c>docs-for-user\StubCode</c>).</summary>
    public const string DocsFolder = "StubCode";

    /// <summary>The name of the write transaction: one transaction covers the whole run, so Ctrl+Z undoes it whole.</summary>
    public const string TransactionName = "StubCode: запись кода-заглушки";

    /// <summary>
    ///     The largest selection that is applied to Revit in one call: <c>SetElementIds</c>/<c>ShowElements</c>
    ///     on tens of thousands of elements blocks the UI and can take Revit down natively.
    /// </summary>
    public const int MaxSelectInRevitCount = 10_000;

    /// <summary>The prefix of the results table column-width keys in the plugin settings.</summary>
    public const string ResultsColumnPrefix = "StubCodeResults";
}
