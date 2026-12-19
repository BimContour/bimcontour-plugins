namespace BimContour.Revit.ModelComparer;

/// <summary>
///     Constants shared by the plugin's services, view models and window.
/// </summary>
public static class ModelComparerConstants
{
    /// <summary>The module name: assembly name, data folder and log file base name.</summary>
    public const string PluginName = "ModelComparer";

    /// <summary>The folder under the shared data root that holds <c>settings.json</c> and the log.</summary>
    public const string SettingsSubfolder = "ModelComparer";

    /// <summary>The subfolder of <c>docs-for-user</c> that holds this plugin's help pages.</summary>
    public const string DocsFolder = "ModelComparer";

    /// <summary>
    ///     The default classification code parameter: the type parameter the quantity schedules are
    ///     built by (read from the instance as a fallback).
    /// </summary>
    public const string DefaultCodeParameterName = "Код по классификатору";

    /// <summary>
    ///     The room purpose parameter. Its column on the «Параметры» tab is filtered by the list of
    ///     its distinct values, not by a text search: the purpose is a naturally small enumerable set
    ///     («МОП», «Собственник (офис)», …), and the list shows which purposes the rows hold.
    /// </summary>
    public const string RoomPurposeParameterName = "Demo_Тип помещения";

    /// <summary>
    ///     The largest selection applied to Revit in one call: <c>SetElementIds</c> on tens of
    ///     thousands of elements blocks the UI for minutes.
    /// </summary>
    public const int MaxSelectInRevitCount = 10_000;

    /// <summary>
    ///     The number of elements between two progress reports of the snapshot reader.
    /// </summary>
    public const int ProgressStep = 1_000;
}
