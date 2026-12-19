using BimContour.Revit.ElementVolume.Core.Settings;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ElementVolume;

/// <summary>
///     The user settings of the module, persisted by the shared UI toolkit (window size/state,
///     column widths) plus the run configuration: the categories, the parameter to fill and the
///     material exclusions.
/// </summary>
public sealed class AppSettings : UiSettings
{
    public AppSettings()
    {
        // Таблице результатов нужна ширина на шесть колонок без горизонтальной прокрутки.
        WindowWidth = 1040;
    }

    /// <summary>
    ///     The element ids of the checked categories, or <see langword="null" /> when the user has
    ///     never saved the selection — then the default «Лестницы» and «Пандусы» categories are
    ///     checked. An empty list is a deliberate choice and stays empty.
    /// </summary>
    public List<long>? CategoryIds { get; set; }

    /// <summary>
    ///     The version of the category catalog the saved <see cref="CategoryIds" /> were picked from.
    ///     The catalog gained subcategories («Марши», «Площадки»): a selection saved before that is
    ///     migrated once, adding the subcategories of the checked parent categories.
    /// </summary>
    public int CategoryCatalogVersion { get; set; }

    /// <summary>The current catalog version; bump it when the offered category tree changes.</summary>
    public const int CurrentCategoryCatalogVersion = 1;

    /// <summary>The instance parameter the volume is written to.</summary>
    public string ParameterName { get; set; } = ElementVolumeSettings.DefaultParameterName;

    /// <summary>The material-name substrings that keep a material out of the volume.</summary>
    public string ExcludedMaterials { get; set; } = ElementVolumeSettings.DefaultExcludedMaterials;

    /// <summary>Whether a missing project parameter is created and bound to the checked categories.</summary>
    public bool CreateProjectParameter { get; set; } = ElementVolumeSettings.DefaultCreateProjectParameter;

    /// <summary>
    ///     Fills the values a settings file written by an older build may lack. Only missing values
    ///     are replaced: an empty material list is a deliberate «no exclusions» choice and is kept.
    /// </summary>
    /// <param name="settings">The loaded settings.</param>
    public static AppSettings Normalize(AppSettings settings)
    {
        settings.ParameterName ??= ElementVolumeSettings.DefaultParameterName;
        settings.ExcludedMaterials ??= ElementVolumeSettings.DefaultExcludedMaterials;
        return settings;
    }
}
