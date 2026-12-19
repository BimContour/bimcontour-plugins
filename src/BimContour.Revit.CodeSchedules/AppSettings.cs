using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.CodeSchedules;

/// <summary>
///     Plugin settings persisted by the shared UI toolkit (window size/state, column widths) plus
///     the classifier table location and the schedule creation behavior.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>
    ///     The default name of the text parameter that stores the classifier code.
    /// </summary>
    public static string DefaultCodeParameterName { get; } = "Код по классификатору";

    /// <summary>
    ///     The default name of the instance parameter that stores the classifier code for
    ///     multi-category schedules: «Код по классификатору» is a type parameter, and type
    ///     parameters are not schedulable in multi-category schedules.
    /// </summary>
    public static string DefaultMultiCategoryCodeParameterName { get; } = "Demo_Код_по_классификатору";

    /// <summary>
    ///     The path to the classifier table workbook («Таблица по заполнению BIM-модели.xlsx»).
    /// </summary>
    public string TableFilePath { get; set; } = string.Empty;

    /// <summary>
    ///     The path to the report semantic model
    ///     («Семантическая модель отчёта — … .json», format bimcontour/report-model).
    /// </summary>
    public string SemanticModelPath { get; set; } = string.Empty;

    /// <summary>
    ///     The name of the text parameter that stores the classifier code. It becomes a field of
    ///     every single-category code schedule (after the required family, type and count fields)
    ///     and the schedule's filter field.
    /// </summary>
    public string CodeParameterName { get; set; } = DefaultCodeParameterName;

    /// <summary>
    ///     The name of the instance parameter used instead of <see cref="CodeParameterName" /> in
    ///     multi-category <em>schedules</em>, where the type parameter is not schedulable. The check
    ///     views do not use it: they filter every position category separately by the code parameter.
    /// </summary>
    public string MultiCategoryCodeParameterName { get; set; } = DefaultMultiCategoryCodeParameterName;

    /// <summary>
    ///     Whether schedules whose name already exists in the model are skipped instead of failing.
    /// </summary>
    public bool SkipExistingSchedules { get; set; } = true;
}
