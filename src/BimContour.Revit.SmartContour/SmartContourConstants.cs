namespace BimContour.Revit.SmartContour;

/// <summary>
///     Constants of the «Умные контуры» module.
/// </summary>
public static class SmartContourConstants
{
    /// <summary>The plugin folder name under the shared data root and next to the module assembly's docs.</summary>
    public const string PluginName = "SmartContour";

    /// <summary>The name of the help folder copied next to the module assembly (<c>docs-for-user\SmartContour</c>).</summary>
    public const string DocsFolder = "SmartContour";

    /// <summary>The crop transaction name: the whole crop change is one undo step.</summary>
    public const string CropTransactionName = "SmartContour: обрезка вида по содержимому";

    /// <summary>The floor contour transaction name: lines and line styles are one undo step.</summary>
    public const string UnionTransactionName = "SmartContour: контур перекрытий";

    /// <summary>The dimension chain transaction name: all chains of a run are one undo step.</summary>
    public const string DimensionTransactionName = "SmartContour: размерные цепочки";

    /// <summary>The prefix of the results table column-width keys in the plugin settings.</summary>
    public const string ResultsColumnPrefix = "SmartContourResults";

    /// <summary>The prefix of the dimension chain table column-width keys in the plugin settings.</summary>
    public const string DimensionsColumnPrefix = "SmartContourDimensions";

    /// <summary>The line style of the perimeter and opening lines.</summary>
    public const string PerimeterLineStyleName = "BimContour_Контур";

    /// <summary>The line style of the covered inner edges.</summary>
    public const string InnerLineStyleName = "BimContour_Контур_внутренние";
}
