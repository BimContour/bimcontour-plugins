namespace BimContour.Revit.DuplicateFinder;

/// <summary>
///     Constants shared by the plugin's services, view models and window.
/// </summary>
public static class DuplicateFinderConstants
{
    /// <summary>The module name: assembly name, data folder and log file base name.</summary>
    public const string PluginName = "DuplicateFinder";

    /// <summary>The folder under the shared data root that holds <c>settings.json</c> and the log.</summary>
    public const string SettingsSubfolder = "DuplicateFinder";

    /// <summary>The subfolder of <c>docs-for-user</c> that holds this plugin's help pages.</summary>
    public const string DocsFolder = "DuplicateFinder";

    /// <summary>The smallest tolerance the check accepts, in millimetres.</summary>
    public const double MinimumToleranceMm = 1;

    /// <summary>The largest tolerance the check accepts, in millimetres.</summary>
    public const double MaximumToleranceMm = 1000;

    /// <summary>The tolerance a fresh installation starts with, in millimetres.</summary>
    public const double DefaultToleranceMm = 20;

    /// <summary>
    ///     The default classification code parameter: the type parameter the quantity schedules are
    ///     built by. A shared nested component with the same code as its parent is a duplicate record.
    /// </summary>
    public const string DefaultCodeParameterName = "Код по классификатору";

    /// <summary>
    ///     The default classification codes that never make a nested pair a duplicate: «999» is the
    ///     project's placeholder for «не классифицировано», such elements are not part of the quantity
    ///     schedules.
    /// </summary>
    public const string DefaultExcludedCodes = "999";

    /// <summary>
    ///     Whether «Основной» prefers the element with a filled classification code. Enabled by
    ///     default: keeping the classified element avoids losing its schedule code when the other
    ///     element of the pair is deleted.
    /// </summary>
    public const bool DefaultPreferFilledCodeAsPrimary = true;

    /// <summary>
    ///     The largest selection applied to Revit in one call: <c>SetElementIds</c>/<c>ShowElements</c>
    ///     on tens of thousands of elements blocks the UI for minutes.
    /// </summary>
    public const int MaxSelectInRevitCount = 10_000;
}
