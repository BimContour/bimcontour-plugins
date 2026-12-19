using BimContour.Revit.StubCode.Core.Definitions;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.StubCode;

/// <summary>
///     User settings of «Элементы без геометрии»: the window size and the results column widths come from
///     <see cref="UiSettings" />, the code parameter, the stub code and the overwrite mode are added
///     here. Persisted as <c>settings.json</c> in the plugin's data folder.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // The default window size of the results table, used until the user resizes the window.
        WindowWidth = 1200;
        WindowHeight = 700;
    }

    /// <summary>The text type parameter the stub code is written into; «Код по классификатору» by default.</summary>
    public string CodeParameterName { get; set; } = StubCodeDefaults.ParameterName;

    /// <summary>The code written into empty elements; «999» («не классифицировано») by default.</summary>
    public string StubCode { get; set; } = StubCodeDefaults.StubCode;

    /// <summary>
    ///     When <see langword="true" />, a non-empty code of the element type is overwritten with the
    ///     stub code. Off by default: only an empty type parameter is filled.
    /// </summary>
    public bool OverwriteExisting { get; set; }
}
