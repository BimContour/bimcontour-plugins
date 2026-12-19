using System.Globalization;
using BimContour.Revit.ElementArea.Models;
using BimContour.Revit.Ui.Localization;

namespace BimContour.Revit.ElementArea.Localization;

/// <summary>
///     The module's user-visible texts in the two supported Revit UI languages. All strings stay
///     <see cref="LocalizedText" /> constants here; the properties resolve them against the session
///     language once at startup (<see cref="UseLanguage" />). The views bind the properties with
///     <c>x:Static</c>, so the DataGrid headers stay plain strings — the column filters, the width
///     persistence and the sort glyphs all require a string header.
/// </summary>
public static class ElementAreaText
{
    private static bool _isRussian = true;

    /// <summary>Remembers the session language; called once from the ribbon setup.</summary>
    /// <param name="isRussian">Whether the Revit UI language is Russian.</param>
    public static void UseLanguage(bool isRussian) => _isRussian = isRussian;

    private static string T(LocalizedText text) => text.Resolve(_isRussian);

    private static readonly LocalizedText AreaTab = new("Площадь", "Area");
    private static readonly LocalizedText CalculateButton = new("Посчитать", "Calculate");
    private static readonly LocalizedText CalculateToolTip = new(
        "Собрать облицовочные элементы и посчитать их площадь по геометрии",
        "Collect the cladding elements and compute their area from the geometry");
    private static readonly LocalizedText DefaultFilterHint = new(
        "По умолчанию считаются DirectShape категории «Стены» с комментарием «Облицовка по грани». Площадь облицовки — лицевая (широкая) плоскость панели: наибольшая плоская грань каждого тела, боковые и торцевые грани не суммируются.",
        "By default the DirectShape elements of the «Walls» category with the «Облицовка по грани» comment are counted. The cladding area is the front (wide) plane of the panel: the largest planar face of each solid, the side and edge faces are not added up.");
    private static readonly LocalizedText CopyButton = new("Скопировать в буфер", "Copy to clipboard");
    private static readonly LocalizedText CopyToolTip = new(
        "Скопировать сводку и видимые строки таблицы (с учётом фильтров) как TSV",
        "Copy the summary and the visible table rows (respecting the column filters) as TSV");
    private static readonly LocalizedText OnlySelectedLabel = new(
        "Только выделенные в модели",
        "Selected in the model only");
    private static readonly LocalizedText OnlySelectedHint = new(
        "Включено — считаются только элементы текущего выделения, в том числе не из облицовки; пустое выделение даёт ошибку. Выключено — облицовка по всему документу.",
        "On — only the current selection is counted, cladding or not; an empty selection is an error. Off — the cladding of the whole document.");
    private static readonly LocalizedText ColumnId = new("ИД", "Id");
    private static readonly LocalizedText ColumnLevel = new("Уровень", "Level");
    private static readonly LocalizedText ColumnArea = new("Площадь, м²", "Area, m²");
    private static readonly LocalizedText EmptyTable = new(
        "Нажмите «Посчитать», чтобы собрать облицовочные элементы и посчитать площадь.",
        "Press «Calculate» to collect the cladding elements and compute their area.");
    private static readonly LocalizedText ElementsLabel = new("Элементов", "Elements");
    private static readonly LocalizedText TotalAreaLabel = new(
        "Площадь облицовки, м²",
        "Cladding area, m²");
    private static readonly LocalizedText NoValue = new("—", "—");
    private static readonly LocalizedText CalculationProgressTitle = new("Площадь элементов", "Element area");
    private static readonly LocalizedText ElementsProgressFormat = new("Элементы — {0}/{1}", "Elements — {0}/{1}");
    private static readonly LocalizedText NoDocument = new(
        "Откройте документ, чтобы посчитать площадь.",
        "Open a document to compute the area.");
    private static readonly LocalizedText NoSelection = new(
        "В модели ничего не выделено: выделите элементы или снимите «Только выделенные в модели».",
        "Nothing is selected in the model: select elements or clear «Selected in the model only».");
    private static readonly LocalizedText NoCladdingElements = new(
        "Облицовочные элементы не найдены: в модели нет DirectShape категории «Стены» с комментарием «Облицовка по грани».",
        "No cladding elements found: the model has no DirectShape of the «Walls» category with the «Облицовка по грани» comment.");
    private static readonly LocalizedText SelectedElementsNotFound = new(
        "Выделенные элементы не найдены в документе.",
        "The selected elements are not found in the document.");
    private static readonly LocalizedText CalculatedSummaryFormat = new(
        "Посчитано: {0} элементов; площадь облицовки (лицевой плоскости): {1} м²",
        "Calculated: {0} elements; cladding area (front plane): {1} m²");
    private static readonly LocalizedText NoGeometrySuffixFormat = new("; без геометрии: {0}", "; without geometry: {0}");
    private static readonly LocalizedText SelectionSuffix = new(
        "; только выделенное в модели",
        "; selected in the model only");
    private static readonly LocalizedText CalculationFailedFormat = new(
        "Не удалось посчитать площадь: {0}",
        "Failed to compute the area: {0}");
    private static readonly LocalizedText Copied = new(
        "Сводка и таблица скопированы в буфер обмена.",
        "The summary and the table are copied to the clipboard.");
    private static readonly LocalizedText CopyFailedFormat = new(
        "Не удалось скопировать в буфер обмена: {0}",
        "Failed to copy to the clipboard: {0}");
    private static readonly LocalizedText CopySummaryFormat = new(
        "Площадь элементов; элементов: {0}; площадь облицовки (лицевой плоскости), м²: {1}",
        "Element area; elements: {0}; cladding area (front plane), m²: {1}");
    private static readonly LocalizedText ColumnStatus = new("Статус", "Status");
    private static readonly LocalizedText ParameterStep = new("Параметр площади", "Area parameter");
    private static readonly LocalizedText ParameterHint = new(
        "Имя параметра-экземпляра типа «Площадь», куда записывается посчитанная площадь. По умолчанию — «Площадь».",
        "The instance parameter of the Area type that receives the computed area. «Площадь» by default.");
    private static readonly LocalizedText CreateProjectParameterLabel = new(
        "Создавать параметр проекта, если его нет",
        "Create the project parameter when missing");
    private static readonly LocalizedText CreateProjectParameterHint = new(
        "Плагин создаст параметр типа «Площадь» и привяжет его к категориям посчитанных элементов. Файл общих параметров документа не изменяется.",
        "The plugin creates a parameter of the Area type and binds it to the categories of the counted elements. The document's shared parameter file is not modified.");
    private static readonly LocalizedText WriteButton = new("Записать площадь", "Write area");
    private static readonly LocalizedText WriteToolTip = new(
        "Записать посчитанную площадь в параметр экземпляра одной транзакцией",
        "Write the computed area into the instance parameter in one transaction");
    private static readonly LocalizedText WriteProgressTitle = new("Запись площади", "Area write");
    private static readonly LocalizedText CommittingProgress = new("Фиксация изменений…", "Committing changes…");
    private static readonly LocalizedText WrittenSummaryFormat = new(
        "Записано: {0}, без изменений: {1}, ошибок: {2}",
        "Written: {0}, unchanged: {1}, errors: {2}");
    private static readonly LocalizedText ToWriteSuffixFormat = new("; к записи: {0}", "; to write: {0}");
    private static readonly LocalizedText NoAreaSuffixFormat = new("; без площади: {0}", "; without area: {0}");
    private static readonly LocalizedText NoParameterSuffixFormat = new("; без параметра: {0}", "; without parameter: {0}");
    private static readonly LocalizedText ReadOnlySuffixFormat = new("; только чтение: {0}", "; read-only: {0}");
    private static readonly LocalizedText WrongTypeSuffixFormat = new("; неверный тип: {0}", "; wrong type: {0}");
    private static readonly LocalizedText WorksetSuffixFormat = new("; не выкуплено: {0}", "; not checked out: {0}");
    private static readonly LocalizedText NothingToWrite = new(
        "Нет строк к записи: все значения уже записаны.",
        "Nothing to write: every value is already stored.");
    private static readonly LocalizedText CreateParameterHint = new(
        "Включите создание параметра в блоке «Параметр площади» или укажите существующее имя.",
        "Enable the parameter creation in the «Area parameter» block or enter an existing name.");
    private static readonly LocalizedText NoParameterWriteHint = new(
        "Нет строк к записи: у части элементов нет параметра — включите создание параметра или укажите существующее имя.",
        "Nothing to write: some elements have no parameter — enable the parameter creation or enter an existing name.");
    private static readonly LocalizedText WriteFailedFormat = new(
        "Не удалось записать площадь: {0}",
        "Failed to write the area: {0}");
    private static readonly LocalizedText DifferentDocument = new(
        "Таблица относится к другому документу — посчитайте площадь заново.",
        "The table belongs to another document — calculate the area again.");
    private static readonly LocalizedText OpenDocumentToWrite = new(
        "Откройте документ, чтобы записать площадь.",
        "Open a document to write the area.");
    private static readonly LocalizedText EmptyParameterName = new(
        "Укажите имя параметра площади.",
        "Enter the area parameter name.");
    private static readonly LocalizedText StatusCalculated = new("К записи", "To write");
    private static readonly LocalizedText StatusNoArea = new("Нет площади", "No area");
    private static readonly LocalizedText StatusNoParameter = new("Нет параметра", "No parameter");
    private static readonly LocalizedText StatusUnchanged = new("Без изменений", "Unchanged");
    private static readonly LocalizedText StatusReadOnly = new("Только чтение", "Read-only");
    private static readonly LocalizedText StatusWrongParameterType = new("Не тип «Площадь»", "Not an Area parameter");
    private static readonly LocalizedText StatusWritten = new("Записано", "Written");
    private static readonly LocalizedText StatusWriteError = new("Ошибка записи", "Write error");
    private static readonly LocalizedText StatusWorksetNotEditable = new(
        "Рабочий набор не выкуплен",
        "Workset not checked out");
    private static readonly LocalizedText IssueEmptyParameterName = new(
        "Укажите имя параметра площади.",
        "Enter the area parameter name.");
    private static readonly LocalizedText IssueProjectParameterWrongTypeFormat = new(
        "Параметр «{0}» уже существует, но его тип — не «Площадь». Укажите другое имя или исправьте тип параметра.",
        "The parameter «{0}» already exists, but its type is not Area. Choose another name or fix the parameter type.");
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
    private static readonly LocalizedText IssueDefinitionFileNotOpenedDetail = new(
        "файл определений плагина не открылся",
        "the plugin definition file could not be opened");
    private static readonly LocalizedText IssueDefinitionNotCreatedDetail = new(
        "Revit не создал определение параметра",
        "Revit did not create the parameter definition");
    private static readonly LocalizedText IssueNoBindableCategoriesDetail = new(
        "ни одна из категорий посчитанных элементов не допускает привязку параметров",
        "none of the counted element categories allows bound parameters");
    private static readonly LocalizedText DetailSuffixFormat = new("{0}: {1}", "{0}: {1}");

    /// <summary>The «Площадь» tab title.</summary>
    public static string AreaTabTitle => T(AreaTab);

    /// <summary>The «Посчитать» button label.</summary>
    public static string CalculateButtonText => T(CalculateButton);

    /// <summary>The tooltip of the «Посчитать» button.</summary>
    public static string CalculateToolTipText => T(CalculateToolTip);

    /// <summary>The hint of the default cladding filter, shown next to the button.</summary>
    public static string DefaultFilterHintText => T(DefaultFilterHint);

    /// <summary>The «Скопировать в буфер» button label.</summary>
    public static string CopyButtonText => T(CopyButton);

    /// <summary>The tooltip of the «Скопировать в буфер» button.</summary>
    public static string CopyToolTipText => T(CopyToolTip);

    /// <summary>The label of the «Только выделенные в модели» switch.</summary>
    public static string OnlySelectedLabelText => T(OnlySelectedLabel);

    /// <summary>The hint of the «Только выделенные в модели» switch.</summary>
    public static string OnlySelectedHintText => T(OnlySelectedHint);

    /// <summary>The header of the element-id column.</summary>
    public static string ColumnIdText => T(ColumnId);

    /// <summary>The header of the level column.</summary>
    public static string ColumnLevelText => T(ColumnLevel);

    /// <summary>The header of the area column.</summary>
    public static string ColumnAreaText => T(ColumnArea);

    /// <summary>The empty-table hint.</summary>
    public static string EmptyTableText => T(EmptyTable);

    /// <summary>The label of the counted-element plaque.</summary>
    public static string ElementsLabelText => T(ElementsLabel);

    /// <summary>The label of the total-area plaque.</summary>
    public static string TotalAreaLabelText => T(TotalAreaLabel);

    /// <summary>The dash shown when a cell or the plaque has no value yet.</summary>
    public static string NoValueText => T(NoValue);

    /// <summary>The title of the calculation progress window.</summary>
    public static string CalculationProgressTitleText => T(CalculationProgressTitle);

    /// <summary>The progress message format; the processed and total element counts are the arguments.</summary>
    public static string ElementsProgressFormatText => T(ElementsProgressFormat);

    /// <summary>The status when there is no document for the calculation.</summary>
    public static string NoDocumentText => T(NoDocument);

    /// <summary>The status when the selection switch is on but nothing is selected.</summary>
    public static string NoSelectionText => T(NoSelection);

    /// <summary>The status when the default filter finds no cladding elements.</summary>
    public static string NoCladdingElementsText => T(NoCladdingElements);

    /// <summary>The status when the selected element ids no longer resolve in the document.</summary>
    public static string SelectedElementsNotFoundText => T(SelectedElementsNotFound);

    /// <summary>The format of the calculation summary; the element count and the total area are the arguments.</summary>
    public static string CalculatedSummaryFormatText => T(CalculatedSummaryFormat);

    /// <summary>The suffix of the summary with the elements that have no readable geometry.</summary>
    public static string NoGeometrySuffixFormatText => T(NoGeometrySuffixFormat);

    /// <summary>The suffix marking a calculation over the model selection.</summary>
    public static string SelectionSuffixText => T(SelectionSuffix);

    /// <summary>The format of an unexpected calculation failure; the exception message is the argument.</summary>
    public static string CalculationFailedText => T(CalculationFailedFormat);

    /// <summary>The status after a successful clipboard copy.</summary>
    public static string CopiedText => T(Copied);

    /// <summary>The format of a clipboard copy failure; the exception message is the argument.</summary>
    public static string CopyFailedText => T(CopyFailedFormat);

    /// <summary>The first line of the copied text: the summary above the table.</summary>
    public static string CopySummaryFormatText => T(CopySummaryFormat);

    /// <summary>The header of the row-status column.</summary>
    public static string ColumnStatusText => T(ColumnStatus);

    /// <summary>The label of the parameter block.</summary>
    public static string ParameterStepTitle => T(ParameterStep);

    /// <summary>The hint of the parameter-name field.</summary>
    public static string ParameterStepHintText => T(ParameterHint);

    /// <summary>The label of the create-project-parameter checkbox.</summary>
    public static string CreateProjectParameterLabelText => T(CreateProjectParameterLabel);

    /// <summary>The hint of the create-project-parameter checkbox.</summary>
    public static string CreateProjectParameterHintText => T(CreateProjectParameterHint);

    /// <summary>The «Записать площадь» button label.</summary>
    public static string WriteButtonText => T(WriteButton);

    /// <summary>The tooltip of the «Записать площадь» button.</summary>
    public static string WriteToolTipText => T(WriteToolTip);

    /// <summary>The title of the write progress window.</summary>
    public static string WriteProgressTitleText => T(WriteProgressTitle);

    /// <summary>The progress message of the commit phase.</summary>
    public static string CommittingProgressText => T(CommittingProgress);

    /// <summary>The format of the write summary; written, unchanged and error counts are the arguments.</summary>
    public static string WrittenSummaryFormatText => T(WrittenSummaryFormat);

    /// <summary>The suffix of the calculation summary with the rows that still need a write.</summary>
    public static string ToWriteSuffixFormatText => T(ToWriteSuffixFormat);

    /// <summary>The suffix of a summary with the elements that have no area.</summary>
    public static string NoAreaSuffixFormatText => T(NoAreaSuffixFormat);

    /// <summary>The suffix of a summary with the elements that have no parameter.</summary>
    public static string NoParameterSuffixFormatText => T(NoParameterSuffixFormat);

    /// <summary>The suffix of a summary with the read-only rows.</summary>
    public static string ReadOnlySuffixFormatText => T(ReadOnlySuffixFormat);

    /// <summary>The suffix of a summary with the rows whose parameter has a wrong type.</summary>
    public static string WrongTypeSuffixFormatText => T(WrongTypeSuffixFormat);

    /// <summary>The suffix of the write summary with the rows whose workset is not owned.</summary>
    public static string WorksetSuffixFormatText => T(WorksetSuffixFormat);

    /// <summary>The status when there is nothing to write.</summary>
    public static string NothingToWriteText => T(NothingToWrite);

    /// <summary>The hint shown when the parameter is missing and its creation is switched off.</summary>
    public static string CreateParameterHintText => T(CreateParameterHint);

    /// <summary>The status when every element still needs a parameter that does not exist.</summary>
    public static string NoParameterWriteHintText => T(NoParameterWriteHint);

    /// <summary>The format of an unexpected write failure; the exception message is the argument.</summary>
    public static string WriteFailedText => T(WriteFailedFormat);

    /// <summary>The status when the table belongs to another document.</summary>
    public static string DifferentDocumentText => T(DifferentDocument);

    /// <summary>The status when there is no document for the write.</summary>
    public static string OpenDocumentToWriteText => T(OpenDocumentToWrite);

    /// <summary>The validation message when the parameter name is empty.</summary>
    public static string EmptyParameterNameText => T(EmptyParameterName);

    /// <summary>The diagnostic detail when the module-owned definition file does not open.</summary>
    public static string IssueDefinitionFileNotOpenedDetailText => T(IssueDefinitionFileNotOpenedDetail);

    /// <summary>The diagnostic detail when Revit does not create the definition.</summary>
    public static string IssueDefinitionNotCreatedDetailText => T(IssueDefinitionNotCreatedDetail);

    /// <summary>The diagnostic detail when no counted category can receive the binding.</summary>
    public static string IssueNoBindableCategoriesDetailText => T(IssueNoBindableCategoriesDetail);

    /// <summary>The row status text of <paramref name="status" />.</summary>
    /// <param name="status">The calculated or written row status.</param>
    public static string RowStatus(AreaRowStatus status) => status switch
    {
        AreaRowStatus.Calculated => T(StatusCalculated),
        AreaRowStatus.NoArea => T(StatusNoArea),
        AreaRowStatus.NoParameter => T(StatusNoParameter),
        AreaRowStatus.Unchanged => T(StatusUnchanged),
        AreaRowStatus.ReadOnly => T(StatusReadOnly),
        AreaRowStatus.WrongParameterType => T(StatusWrongParameterType),
        AreaRowStatus.Written => T(StatusWritten),
        AreaRowStatus.WriteError => T(StatusWriteError),
        AreaRowStatus.WorksetNotEditable => T(StatusWorksetNotEditable),
        _ => status.ToString()
    };

    /// <summary>
    ///     The localized description of a run-level write problem. The optional detail is appended after
    ///     a colon — it is usually the exception message of the Revit API and stays in its own language.
    /// </summary>
    /// <param name="issue">The run-level problem.</param>
    /// <param name="parameterName">The configured parameter name for the wrong-type message.</param>
    /// <param name="detail">The API detail, or <see langword="null" /> when there is none.</param>
    public static string DescribeIssue(AreaWriteIssue issue, string parameterName, string? detail)
    {
        var message = issue switch
        {
            AreaWriteIssue.None => string.Empty,
            AreaWriteIssue.EmptyParameterName => T(IssueEmptyParameterName),
            AreaWriteIssue.ProjectParameterWrongType => string.Format(
                CultureInfo.CurrentCulture,
                T(IssueProjectParameterWrongTypeFormat),
                parameterName),
            AreaWriteIssue.ProjectParameterCreationFailed => T(IssueProjectParameterCreationFailed),
            AreaWriteIssue.ProjectParameterBindingFailed => T(IssueProjectParameterBindingFailed),
            AreaWriteIssue.TypeParameterBinding => T(IssueTypeParameterBinding),
            AreaWriteIssue.WorksetCheckoutFailed => T(IssueWorksetCheckoutFailed),
            _ => issue.ToString()
        };

        if (string.IsNullOrWhiteSpace(detail)) return message;

        return string.Format(CultureInfo.CurrentCulture, T(DetailSuffixFormat), message, detail!.Trim());
    }
}
