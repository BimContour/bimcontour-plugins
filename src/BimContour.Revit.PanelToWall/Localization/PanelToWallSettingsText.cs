using System.Globalization;
using BimContour.Revit.Ui.Localization;

namespace BimContour.Revit.PanelToWall.Localization;

/// <summary>
///     The module's «Настройки» tab texts in the two supported Revit UI languages. Kept separate from
///     <see cref="PanelToWallText" /> so the settings tab stays readable as a self-contained form.
/// </summary>
public static class PanelToWallSettingsText
{
    private static bool _isRussian = true;

    /// <summary>Remembers the session language; called from the module language setup.</summary>
    /// <param name="isRussian">Whether the Revit UI language is Russian.</param>
    public static void UseLanguage(bool isRussian) => _isRussian = isRussian;

    private static string T(LocalizedText text) => text.Resolve(_isRussian);

    private static string F(string format, params object[] args) => string.Format(CultureInfo.CurrentCulture, format, args);

    private static readonly LocalizedText Tab = new("Настройки", "Settings");
    private static readonly LocalizedText TypesSection = new("Типы и классификация", "Types and classification");
    private static readonly LocalizedText TypesHint = new(
        "Списки типов строятся по активному документу при открытии окна. Новый тип стены создаётся один раз на имя «<префикс>_<толщина>» и переиспользуется всеми витражами запуска; существующий тип с тем же именем берётся, только если совпадает по толщине и материалу.",
        "Type lists are built from the active document when the window opens. A new wall type is created once per name «<prefix>_<thickness>» and reused by every curtain wall of the run; an existing type with that name is used only when its thickness and material match.");
    private static readonly LocalizedText TargetPanelType = new("Целевой тип панели (нижний ряд):", "Target panel type (bottom row):");
    private static readonly LocalizedText TargetPanelTypeHint = new(
        "Выбирается из типов панелей, найденных в документе; по умолчанию ADSK_Минвата_240 мм.",
        "Selected from the panel types found in the document; the default is ADSK_Минвата_240 мм.");
    private static readonly LocalizedText BaseType = new("Базовый тип стены:", "Base wall type:");
    private static readonly LocalizedText BaseTypeHint = new(
        "Выбирается из однослойных базовых стен документа; из неё берутся параметры, классификатор и рабочий набор.",
        "Selected from the document's single-layer basic walls; its parameters, classifier and workset are inherited.");
    private static readonly LocalizedText FallbackTypes = new("Запасные базовые типы:", "Fallback base types:");
    private static readonly LocalizedText FallbackTypesHint = new(
        "Отметьте запасные типы из списка однослойных стен (можно выбрать несколько); они проверяются, если базового типа нет в документе. По умолчанию ADSK_Наружная_Утеплитель_150.",
        "Tick fallback types from the single-layer wall list (several may be selected); they are tried when the base type is missing in the document. The default is ADSK_Наружная_Утеплитель_150.");
    private static readonly LocalizedText NewTypePrefix = new("Префикс имени нового типа:", "New wall type name prefix:");
    private static readonly LocalizedText NewTypePrefixHint = new(
        "Выбирается из префиксов однослойных стен документа (включая базовый тип). Это не существующий тип, а префикс имени: к нему добавляется толщина панели в мм (УТЕПЛИТЕЛЬ ЗА ПАНЕЛЯМИ_240).",
        "Selected from the document's single-layer wall prefixes (including the base type). This is not an existing type but a name prefix: the panel thickness in mm is appended (УТЕПЛИТЕЛЬ ЗА ПАНЕЛЯМИ_240).");
    private static readonly LocalizedText IfcExportAs = new("Класс IFC (IfcExportAs):", "IFC class (IfcExportAs):");
    private static readonly LocalizedText IfcExportAsHint = new(
        "Выбирается из списка классов; записывается в новые стены, если параметр есть. По умолчанию IfcWall.",
        "Selected from the class list; written to the new walls when the parameter exists. The default is IfcWall.");
    private static readonly LocalizedText RulesSection = new("Условия отбора и допуски", "Selection conditions and tolerances");
    private static readonly LocalizedText RulesHint = new(
        "Числа читаются при следующем «Взять выделение» и запуске; нечисловые значения заменяются допустимыми. Жёсткие проверки: нижний ряд целиком из целевых панелей, без окон/дверей и стен-панелей; над каждой панелью ровно одна стена-панель; витраж прямой.",
        "Numbers are read on the next «Take selection» and run; invalid values are replaced with valid ones. Fixed checks: the bottom row consists of target panels only, with no windows/doors or wall-panels; exactly one wall-panel above each panel; the curtain wall is straight.");
    private static readonly LocalizedText MaxGap = new("Максимальный зазор над нижним рядом, мм:", "Maximum gap above the bottom row, mm:");
    private static readonly LocalizedText MaxGapHint = new(
        "Разница отметок верха нижних панелей и нижней U-линии; по умолчанию 30, в модели обычно 10.",
        "The difference between the bottom panel tops and the lower U grid line; the default is 30, the model usually has 10.");
    private static readonly LocalizedText AboveStartTolerance = new("Допуск начала стены-панели, мм:", "Wall-panel start tolerance, mm:");
    private static readonly LocalizedText AboveStartToleranceHint = new(
        "Насколько стена-панель над рядом может начинаться выше нижней U-линии; по умолчанию 2.",
        "How far the wall-panel above the row may start above the lower U grid line; the default is 2.");
    private static readonly LocalizedText VerticalMullionThreshold = new("Вертикальный импост от, мм:", "Vertical mullion threshold, mm:");
    private static readonly LocalizedText VerticalMullionThresholdHint = new(
        "Импост с высотой больше этого значения считается вертикальным; по умолчанию 60.",
        "A mullion taller than this value is treated as vertical; the default is 60.");
    private static readonly LocalizedText MullionBoundaryTolerance = new("Допуск привязки импостов, мм:", "Mullion alignment tolerance, mm:");
    private static readonly LocalizedText MullionBoundaryToleranceHint = new(
        "Насколько концы импоста могут отстоять от отметок ряда; по умолчанию 2.",
        "How far the mullion ends may differ from the row elevations; the default is 2.");
    private static readonly LocalizedText UngroupGroups = new(
        "Разгруппировывать группы Revit перед заменой",
        "Ungroup Revit groups before replacing");
    private static readonly LocalizedText UngroupGroupsHint = new(
        "Группы, содержащие обрабатываемые витражи и их элементы, разгруппировываются (необратимо), затем плагин заменяет ряд — ошибки «группы можно изменять только в режиме…» не будет. Выключено — такие витражи пропускаются. По умолчанию включено.",
        "Groups containing the processed curtain walls and their elements are ungrouped (irreversibly), then the plugin replaces the row — the «groups can only be edited in group edit mode» error does not occur. When off, such curtain walls are skipped. Enabled by default.");
    private static readonly LocalizedText SaveButton = new("Сохранить настройки", "Save settings");
    private static readonly LocalizedText Saved = new(
        "Настройки сохранены. Они применятся при следующем «Взять выделение» или запуске.",
        "Settings saved. They apply on the next «Take selection» or run.");
    private static readonly LocalizedText SaveFailed = new("Не удалось сохранить настройки: {0}", "Failed to save settings: {0}");

    /// <summary>The «Настройки» tab title.</summary>
    public static string TabTitleText => T(Tab);

    public static string TypesSectionTitleText => T(TypesSection);
    public static string TypesHintText => T(TypesHint);
    public static string TargetPanelTypeLabelText => T(TargetPanelType);
    public static string TargetPanelTypeHintText => T(TargetPanelTypeHint);
    public static string BaseTypeLabelText => T(BaseType);
    public static string BaseTypeHintText => T(BaseTypeHint);
    public static string FallbackTypesLabelText => T(FallbackTypes);
    public static string FallbackTypesHintText => T(FallbackTypesHint);
    public static string NewTypePrefixLabelText => T(NewTypePrefix);
    public static string NewTypePrefixHintText => T(NewTypePrefixHint);
    public static string IfcExportAsLabelText => T(IfcExportAs);
    public static string IfcExportAsHintText => T(IfcExportAsHint);
    public static string RulesSectionTitleText => T(RulesSection);
    public static string RulesHintText => T(RulesHint);
    public static string MaxGapLabelText => T(MaxGap);
    public static string MaxGapHintText => T(MaxGapHint);
    public static string AboveStartToleranceLabelText => T(AboveStartTolerance);
    public static string AboveStartToleranceHintText => T(AboveStartToleranceHint);
    public static string VerticalMullionThresholdLabelText => T(VerticalMullionThreshold);
    public static string VerticalMullionThresholdHintText => T(VerticalMullionThresholdHint);
    public static string MullionBoundaryToleranceLabelText => T(MullionBoundaryTolerance);
    public static string MullionBoundaryToleranceHintText => T(MullionBoundaryToleranceHint);
    public static string UngroupGroupsLabelText => T(UngroupGroups);
    public static string UngroupGroupsHintText => T(UngroupGroupsHint);
    public static string SaveButtonText => T(SaveButton);
    public static string SavedStatusText => T(Saved);
    public static string SaveFailedFormatText => T(SaveFailed);
}
