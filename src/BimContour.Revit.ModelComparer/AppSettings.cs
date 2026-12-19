using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ModelComparer;

/// <summary>
///     User settings of «Сравнение моделей». <see cref="UiSettings" /> already provides the window
///     size and the column widths; the comparison parameters are added here and persisted as
///     <c>settings.json</c> in the plugin's data folder.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>
    ///     The classification code parameter, read from the element type first and from the instance
    ///     as a fallback. The only parameter compared in v1.
    /// </summary>
    public string CodeParameterName { get; set; } = ModelComparerConstants.DefaultCodeParameterName;

    /// <summary>
    ///     The path to the classifier workbook («Таблица по заполнению BIM-модели.xlsx») the «Параметры» tab
    ///     reads the required parameters of a code from. Empty until the user picks the file.
    /// </summary>
    public string ParameterTableFilePath { get; set; } = string.Empty;

    /// <summary>
    ///     Whether the comparison also reads the elements of the loaded linked models of both
    ///     documents. Off by default: the plugin compares the two models themselves.
    /// </summary>
    public bool IncludeLinkedElements { get; set; }

    /// <summary>
    ///     Whether the comparison also reads the geometry of every matched element and reports the
    ///     pairs whose geometry changed. On by default: the geometry check is the second dimension of
    ///     the run, independent of the parameters and codes.
    /// </summary>
    public bool IncludeGeometry { get; set; } = true;
}
