using System.Globalization;
using BimContour.Revit.ElementVolume.Core.Volume;
using BimContour.Revit.Ui.Localization;

namespace BimContour.Revit.ElementVolume.Localization;

/// <summary>
///     The module's user-visible texts in the two supported Revit UI languages. All strings stay
///     <see cref="LocalizedText" /> constants here; the properties resolve them against the session
///     language once at startup (<see cref="UseLanguage" />). The views bind the properties with
///     <c>x:Static</c>, so the DataGrid headers stay plain strings — the column filters, the width
///     persistence and the sort glyphs all require a string header.
/// </summary>
public static class ElementVolumeText
{
    private static bool _isRussian = true;

    /// <summary>Remembers the session language; called once from the ribbon setup.</summary>
    /// <param name="isRussian">Whether the Revit UI language is Russian.</param>
    public static void UseLanguage(bool isRussian) => _isRussian = isRussian;

    private static string T(LocalizedText text) => text.Resolve(_isRussian);

    private static readonly LocalizedText SettingsTab = new("Настройки", "Settings");
    private static readonly LocalizedText CalculationTab = new("Расчёт", "Calculation");
    private static readonly LocalizedText CategoriesStep = new("Шаг 1. Категории", "Step 1. Categories");
    private static readonly LocalizedText CategoriesHint = new(
        "Объём считается только для элементов отмеченных категорий. По умолчанию отмечены «Лестницы» и «Пандусы» — у них нет встроенного параметра «Объём».",
        "The volume is computed only for the elements of the checked categories. «Stairs» and «Ramps» are checked by default — they have no built-in volume parameter.");
    private static readonly LocalizedText CategoriesLabel = new("Категории модели", "Model categories");
    private static readonly LocalizedText SelectedCategoriesFormat = new("Выбрано категорий: {0}", "Categories selected: {0}");
    private static readonly LocalizedText ParameterStep = new("Шаг 2. Параметр объёма", "Step 2. Volume parameter");
    private static readonly LocalizedText ParameterHint = new(
        "Имя параметра-экземпляра, куда записывается объём. Если параметра нет, оставьте создание включённым: плагин создаст параметр проекта и привяжет его к отмеченным категориям.",
        "The instance parameter that receives the volume. When it is missing, keep the creation enabled: the plugin creates the project parameter and binds it to the checked categories.");
    private static readonly LocalizedText ParameterNameLabel = new("Имя параметра", "Parameter name");
    private static readonly LocalizedText CreateProjectParameterLabel = new(
        "Создавать параметр проекта, если его нет",
        "Create the project parameter when missing");
    private static readonly LocalizedText CreateProjectParameterHint = new(
        "Плагин создаст параметр типа «Объём» и привяжет его к отмеченным категориям. Файл общих параметров документа не изменяется.",
        "The plugin creates a Volume parameter and binds it to the checked categories. The document's shared parameter file is not modified.");
    private static readonly LocalizedText ExclusionsStep = new(
        "Шаг 3. Исключаемые материалы",
        "Step 3. Excluded materials");
    private static readonly LocalizedText ExclusionsHint = new(
        "Материалы, в имени которых есть любая из подстрок, не входят в объём. Разделители — «;» и «,», регистр не важен.",
        "Materials whose name contains any of the substrings are left out of the volume. Separators are «;» and «,»; the match is case-insensitive.");
    private static readonly LocalizedText ExcludedMaterialsLabel = new(
        "Подстроки имён материалов",
        "Material name substrings");
    private static readonly LocalizedText SaveButton = new("Сохранить", "Save");
    private static readonly LocalizedText SettingsSaved = new("Настройки сохранены.", "Settings saved.");
    private static readonly LocalizedText SettingsLoadFailedFormat = new(
        "Не удалось загрузить настройки: {0}",
        "Failed to load the settings: {0}");
    private static readonly LocalizedText SettingsSaveFailedFormat = new(
        "Не удалось сохранить настройки: {0}",
        "Failed to save the settings: {0}");
    private static readonly LocalizedText NoDocumentForSettings = new(
        "Откройте документ, чтобы настроить объём.",
        "Open a document to configure the volume.");
    private static readonly LocalizedText NoCategoriesSelected = new(
        "Отметьте хотя бы одну категорию.",
        "Check at least one category.");
    private static readonly LocalizedText EmptyParameterName = new(
        "Укажите имя параметра объёма.",
        "Enter the volume parameter name.");
    private static readonly LocalizedText CalculateButton = new("Рассчитать", "Calculate");
    private static readonly LocalizedText WriteButton = new("Записать", "Write");
    private static readonly LocalizedText CalculateToolTip = new(
        "Собрать элементы отмеченных категорий и посчитать объём по материалам",
        "Collect the elements of the checked categories and compute the volume from their materials");
    private static readonly LocalizedText WriteToolTip = new(
        "Записать посчитанный объём в параметр одной транзакцией",
        "Write the computed volume into the parameter in one transaction");
    private static readonly LocalizedText ColumnId = new("Id", "Id");
    private static readonly LocalizedText ColumnCategory = new("Категория", "Category");
    private static readonly LocalizedText ColumnType = new("Тип", "Type");
    private static readonly LocalizedText ColumnVolume = new("Объём, м³", "Volume, m³");
    private static readonly LocalizedText ColumnCurrentValue = new("Текущее значение, м³", "Current value, m³");
    private static readonly LocalizedText ColumnStatus = new("Статус", "Status");
    private static readonly LocalizedText EmptyTable = new(
        "Нажмите «Рассчитать», чтобы посчитать объём.",
        "Press «Calculate» to compute the volume.");
    private static readonly LocalizedText CalculatedSummaryFormat = new(
        "Рассчитано: {0}; к записи: {1}",
        "Calculated: {0}; to write: {1}");
    private static readonly LocalizedText WrittenSummaryFormat = new(
        "Записано: {0}, без изменений: {1}, ошибок: {2}",
        "Written: {0}, unchanged: {1}, errors: {2}");
    private static readonly LocalizedText NoVolumeSuffixFormat = new("; без объёма: {0}", "; without volume: {0}");
    private static readonly LocalizedText NoParameterSuffixFormat = new("; без параметра: {0}", "; without parameter: {0}");
    private static readonly LocalizedText UnchangedSuffixFormat = new("; без изменений: {0}", "; unchanged: {0}");
    private static readonly LocalizedText ReadOnlySuffixFormat = new("; только чтение: {0}", "; read-only: {0}");
    private static readonly LocalizedText WrongTypeSuffixFormat = new("; неверный тип: {0}", "; wrong type: {0}");
    private static readonly LocalizedText WorksetSuffixFormat = new("; не выкуплено: {0}", "; not checked out: {0}");
    private static readonly LocalizedText NothingToWrite = new(
        "Нет строк к записи: все значения уже записаны.",
        "Nothing to write: every value is already stored.");
    private static readonly LocalizedText CreateParameterHint = new(
        "Включите создание параметра на вкладке «Настройки» или укажите существующее имя.",
        "Enable the parameter creation on the «Settings» tab or enter an existing name.");
    private static readonly LocalizedText NoParameterWriteHint = new(
        "Нет строк к записи: у части элементов нет параметра — включите создание параметра или укажите существующее имя.",
        "Nothing to write: some elements have no parameter — enable the parameter creation or enter an existing name.");
    private static readonly LocalizedText NoElementsInCategories = new(
        "В выбранных категориях нет элементов.",
        "There are no elements in the checked categories.");
    private static readonly LocalizedText CalculationFailedFormat = new(
        "Не удалось рассчитать объём: {0}",
        "Failed to compute the volume: {0}");
    private static readonly LocalizedText WriteFailedFormat = new(
        "Не удалось записать объём: {0}",
        "Failed to write the volume: {0}");
    private static readonly LocalizedText DifferentDocument = new(
        "Таблица относится к другому документу — рассчитайте объём заново.",
        "The table belongs to another document — calculate the volume again.");
    private static readonly LocalizedText OpenDocumentToCalculate = new(
        "Откройте документ, чтобы рассчитать объём.",
        "Open a document to calculate the volume.");
    private static readonly LocalizedText OpenDocumentToWrite = new(
        "Откройте документ, чтобы записать объём.",
        "Open a document to write the volume.");
    private static readonly LocalizedText CalculationProgressTitle = new("Расчёт объёма", "Volume calculation");
    private static readonly LocalizedText WriteProgressTitle = new("Запись объёма", "Volume write");
    private static readonly LocalizedText ElementsProgressFormat = new("Элементы — {0}/{1}", "Elements — {0}/{1}");
    private static readonly LocalizedText CommittingProgress = new("Фиксация изменений…", "Committing changes…");
    private static readonly LocalizedText StatusCalculated = new("К записи", "To write");
    private static readonly LocalizedText StatusNoVolume = new("Нет объёма", "No volume");
    private static readonly LocalizedText StatusNoParameter = new("Нет параметра", "No parameter");
    private static readonly LocalizedText StatusUnchanged = new("Без изменений", "Unchanged");
    private static readonly LocalizedText StatusReadOnly = new("Только чтение", "Read-only");
    private static readonly LocalizedText StatusWrongParameterType = new("Не тип «Объём»", "Not a Volume parameter");
    private static readonly LocalizedText StatusWritten = new("Записано", "Written");
    private static readonly LocalizedText StatusWriteError = new("Ошибка записи", "Write error");
    private static readonly LocalizedText StatusWorksetNotEditable = new(
        "Рабочий набор не выкуплен",
        "Workset not checked out");
    private static readonly LocalizedText IssueProjectParameterWrongTypeFormat = new(
        "Параметр «{0}» уже существует, но его тип — не «Объём». Укажите другое имя или исправьте тип параметра.",
        "The parameter «{0}» already exists, but its type is not Volume. Choose another name or fix the parameter type.");
    private static readonly LocalizedText IssueProjectParameterCreationFailed = new(
        "Не удалось создать параметр проекта.",
        "The project parameter could not be created.");
    private static readonly LocalizedText IssueProjectParameterBindingFailed = new(
        "Не удалось привязать параметр к категориям. У категории может быть встроенный параметр с этим именем — выберите другое имя или другую категорию.",
        "The parameter could not be bound to the categories. A category may already have a built-in parameter with this name — choose another name or category.");
    private static readonly LocalizedText IssueTypeParameterBinding = new(
        "Параметр привязан как параметр типа — модулю нужен параметр экземпляра.",
        "The parameter is bound as a type parameter — the module needs an instance parameter.");
    private static readonly LocalizedText IssueWorksetCheckoutFailed = new(
        "Не удалось выкупить рабочие наборы.",
        "The worksets could not be checked out.");
    private static readonly LocalizedText DetailSuffixFormat = new("{0}: {1}", "{0}: {1}");
    private static readonly LocalizedText IssueDefinitionFileNotOpenedDetail = new(
        "файл определений плагина не открылся",
        "the plugin definition file could not be opened");
    private static readonly LocalizedText IssueDefinitionNotCreatedDetail = new(
        "Revit не создал определение параметра",
        "Revit did not create the parameter definition");
    private static readonly LocalizedText IssueNoBindableCategoriesDetail = new(
        "ни одна из выбранных категорий не допускает привязку параметров",
        "none of the selected categories allows bound parameters");

    /// <summary>The «Настройки» tab title.</summary>
    public static string SettingsTabTitle => T(SettingsTab);

    /// <summary>The «Расчёт» tab title.</summary>
    public static string CalculationTabTitle => T(CalculationTab);

    /// <summary>The title of the categories step.</summary>
    public static string CategoriesStepTitle => T(CategoriesStep);

    /// <summary>The hint of the categories step.</summary>
    public static string CategoriesStepHint => T(CategoriesHint);

    /// <summary>The label above the category list.</summary>
    public static string CategoriesLabelText => T(CategoriesLabel);

    /// <summary>The format of the selected-category counter.</summary>
    public static string SelectedCategoriesFormatText => T(SelectedCategoriesFormat);

    /// <summary>The title of the parameter step.</summary>
    public static string ParameterStepTitle => T(ParameterStep);

    /// <summary>The hint of the parameter step.</summary>
    public static string ParameterStepHint => T(ParameterHint);

    /// <summary>The label of the parameter-name field.</summary>
    public static string ParameterNameLabelText => T(ParameterNameLabel);

    /// <summary>The label of the create-project-parameter checkbox.</summary>
    public static string CreateProjectParameterLabelText => T(CreateProjectParameterLabel);

    /// <summary>The hint of the create-project-parameter checkbox.</summary>
    public static string CreateProjectParameterHintText => T(CreateProjectParameterHint);

    /// <summary>The title of the exclusions step.</summary>
    public static string ExclusionsStepTitle => T(ExclusionsStep);

    /// <summary>The hint of the exclusions step.</summary>
    public static string ExclusionsStepHint => T(ExclusionsHint);

    /// <summary>The label of the excluded-material field.</summary>
    public static string ExcludedMaterialsLabelText => T(ExcludedMaterialsLabel);

    /// <summary>The «Сохранить» button label.</summary>
    public static string SaveButtonText => T(SaveButton);

    /// <summary>The status after the settings were saved.</summary>
    public static string SettingsSavedText => T(SettingsSaved);

    /// <summary>The format of the settings load failure; the exception message is the argument.</summary>
    public static string SettingsLoadFailedText => T(SettingsLoadFailedFormat);

    /// <summary>The format of the settings save failure; the exception message is the argument.</summary>
    public static string SettingsSaveFailedText => T(SettingsSaveFailedFormat);

    /// <summary>The status when the settings tab has no document to read.</summary>
    public static string NoDocumentForSettingsText => T(NoDocumentForSettings);

    /// <summary>The validation message when no category is checked.</summary>
    public static string NoCategoriesSelectedText => T(NoCategoriesSelected);

    /// <summary>The validation message when the parameter name is empty.</summary>
    public static string EmptyParameterNameText => T(EmptyParameterName);

    /// <summary>The «Рассчитать» button label.</summary>
    public static string CalculateButtonText => T(CalculateButton);

    /// <summary>The «Записать» button label.</summary>
    public static string WriteButtonText => T(WriteButton);

    /// <summary>The tooltip of the «Рассчитать» button.</summary>
    public static string CalculateToolTipText => T(CalculateToolTip);

    /// <summary>The tooltip of the «Записать» button.</summary>
    public static string WriteToolTipText => T(WriteToolTip);

    /// <summary>The header of the Id column.</summary>
    public static string ColumnIdText => T(ColumnId);

    /// <summary>The header of the category column.</summary>
    public static string ColumnCategoryText => T(ColumnCategory);

    /// <summary>The header of the type column.</summary>
    public static string ColumnTypeText => T(ColumnType);

    /// <summary>The header of the computed-volume column.</summary>
    public static string ColumnVolumeText => T(ColumnVolume);

    /// <summary>The header of the current-value column.</summary>
    public static string ColumnCurrentValueText => T(ColumnCurrentValue);

    /// <summary>The header of the status column.</summary>
    public static string ColumnStatusText => T(ColumnStatus);

    /// <summary>The empty-table hint.</summary>
    public static string EmptyTableText => T(EmptyTable);

    /// <summary>The format of the calculation summary; the total and the rows-to-write counts are the arguments.</summary>
    public static string CalculatedSummaryFormatText => T(CalculatedSummaryFormat);

    /// <summary>The format of the write summary; written, unchanged and error counts are the arguments.</summary>
    public static string WrittenSummaryFormatText => T(WrittenSummaryFormat);

    /// <summary>The suffix of the calculation summary with the elements without volume.</summary>
    public static string NoVolumeSuffixFormatText => T(NoVolumeSuffixFormat);

    /// <summary>The suffix of the calculation summary with the elements without a parameter.</summary>
    public static string NoParameterSuffixFormatText => T(NoParameterSuffixFormat);

    /// <summary>The suffix of the calculation summary with the unchanged rows.</summary>
    public static string UnchangedSuffixFormatText => T(UnchangedSuffixFormat);

    /// <summary>The suffix of the summary with the read-only rows.</summary>
    public static string ReadOnlySuffixFormatText => T(ReadOnlySuffixFormat);

    /// <summary>The suffix of the summary with the rows whose parameter has a wrong type.</summary>
    public static string WrongTypeSuffixFormatText => T(WrongTypeSuffixFormat);

    /// <summary>The suffix of the write summary with the rows whose workset is not owned.</summary>
    public static string WorksetSuffixFormatText => T(WorksetSuffixFormat);

    /// <summary>The status when there is nothing to write.</summary>
    public static string NothingToWriteText => T(NothingToWrite);

    /// <summary>The hint shown when the parameter is missing and its creation is switched off.</summary>
    public static string CreateParameterHintText => T(CreateParameterHint);

    /// <summary>The status when every element still needs a parameter that does not exist.</summary>
    public static string NoParameterWriteHintText => T(NoParameterWriteHint);

    /// <summary>The status when the selected categories hold no elements.</summary>
    public static string NoElementsInCategoriesText => T(NoElementsInCategories);

    /// <summary>The format of an unexpected calculation failure; the exception message is the argument.</summary>
    public static string CalculationFailedText => T(CalculationFailedFormat);

    /// <summary>The format of an unexpected write failure; the exception message is the argument.</summary>
    public static string WriteFailedText => T(WriteFailedFormat);

    /// <summary>The status when the table belongs to another document.</summary>
    public static string DifferentDocumentText => T(DifferentDocument);

    /// <summary>The status when there is no document for the calculation.</summary>
    public static string OpenDocumentToCalculateText => T(OpenDocumentToCalculate);

    /// <summary>The status when there is no document for the write.</summary>
    public static string OpenDocumentToWriteText => T(OpenDocumentToWrite);

    /// <summary>The title of the calculation progress window.</summary>
    public static string CalculationProgressTitleText => T(CalculationProgressTitle);

    /// <summary>The title of the write progress window.</summary>
    public static string WriteProgressTitleText => T(WriteProgressTitle);

    /// <summary>The progress message format; the processed and total element counts are the arguments.</summary>
    public static string ElementsProgressFormatText => T(ElementsProgressFormat);

    /// <summary>The progress message of the commit phase.</summary>
    public static string CommittingProgressText => T(CommittingProgress);

    /// <summary>The diagnostic detail when the module-owned definition file does not open.</summary>
    public static string IssueDefinitionFileNotOpenedDetailText => T(IssueDefinitionFileNotOpenedDetail);

    /// <summary>The diagnostic detail when Revit does not create the definition.</summary>
    public static string IssueDefinitionNotCreatedDetailText => T(IssueDefinitionNotCreatedDetail);

    /// <summary>The diagnostic detail when no selected category can receive the binding.</summary>
    public static string IssueNoBindableCategoriesDetailText => T(IssueNoBindableCategoriesDetail);

    /// <summary>The row status text of <paramref name="status" />.</summary>
    /// <param name="status">The calculated or written row status.</param>
    public static string RowStatus(VolumeStatus status) => status switch
    {
        VolumeStatus.Calculated => T(StatusCalculated),
        VolumeStatus.NoVolume => T(StatusNoVolume),
        VolumeStatus.NoParameter => T(StatusNoParameter),
        VolumeStatus.Unchanged => T(StatusUnchanged),
        VolumeStatus.ReadOnly => T(StatusReadOnly),
        VolumeStatus.WrongParameterType => T(StatusWrongParameterType),
        VolumeStatus.Written => T(StatusWritten),
        VolumeStatus.WriteError => T(StatusWriteError),
        VolumeStatus.WorksetNotEditable => T(StatusWorksetNotEditable),
        _ => status.ToString()
    };

    /// <summary>
    ///     The localized description of a run-level problem. The optional detail is appended after a
    ///     colon — it is usually the exception message of the Revit API and stays in its own language.
    /// </summary>
    /// <param name="issue">The run-level problem.</param>
    /// <param name="parameterName">The configured parameter name for the wrong-type message.</param>
    /// <param name="detail">The API detail, or <see langword="null" /> when there is none.</param>
    public static string DescribeIssue(VolumeIssue issue, string parameterName, string? detail)
    {
        var message = issue switch
        {
            VolumeIssue.None => string.Empty,
            VolumeIssue.ProjectParameterWrongType => string.Format(
                CultureInfo.InvariantCulture,
                T(IssueProjectParameterWrongTypeFormat),
                parameterName),
            VolumeIssue.ProjectParameterCreationFailed => T(IssueProjectParameterCreationFailed),
            VolumeIssue.ProjectParameterBindingFailed => T(IssueProjectParameterBindingFailed),
            VolumeIssue.TypeParameterBinding => T(IssueTypeParameterBinding),
            VolumeIssue.WorksetCheckoutFailed => T(IssueWorksetCheckoutFailed),
            _ => issue.ToString()
        };

        if (string.IsNullOrWhiteSpace(detail)) return message;

        return string.Format(CultureInfo.InvariantCulture, T(DetailSuffixFormat), message, detail!.Trim());
    }
}
