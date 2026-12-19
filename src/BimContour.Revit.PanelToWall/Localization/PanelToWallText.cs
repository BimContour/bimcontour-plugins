using System.Globalization;
using BimContour.Revit.PanelToWall.Models;
using BimContour.Revit.Ui.Localization;

namespace BimContour.Revit.PanelToWall.Localization;

/// <summary>
///     The module's user-visible texts in the two supported Revit UI languages. All strings stay
///     <see cref="LocalizedText" /> constants here; the properties resolve them against the session
///     language once at startup (<see cref="UseLanguage" />). The views bind the properties with
///     <c>x:Static</c>, so the DataGrid headers stay plain strings — the column filters, the width
///     persistence and the sort glyphs all require a string header.
/// </summary>
public static class PanelToWallText
{
    private static bool _isRussian = true;

    /// <summary>Remembers the session language; called once from the ribbon setup.</summary>
    /// <param name="isRussian">Whether the Revit UI language is Russian.</param>
    public static void UseLanguage(bool isRussian) => _isRussian = isRussian;

    private static string T(LocalizedText text) => text.Resolve(_isRussian);

    private static string F(string format, params object[] args) => string.Format(CultureInfo.CurrentCulture, format, args);

    private static readonly LocalizedText Tab = new("Витражи", "Curtain walls");
    private static readonly LocalizedText ResultsTab = new("Результаты", "Results");
    private static readonly LocalizedText ColumnResult = new("Результат", "Result");
    private static readonly LocalizedText ResultsSummary = new(
        "Обработано витражей: {0}; готово: {1}; ошибок: {2}.",
        "Curtain walls processed: {0}; done: {1}; errors: {2}.");
    private static readonly LocalizedText ResultsEmpty = new(
        "Результатов пока нет. Запустите замену нижнего ряда.",
        "No results yet. Run the bottom-row replacement.");
    private static readonly LocalizedText ReadSelectionButton = new("Взять выделение", "Take selection");
    private static readonly LocalizedText ReadSelectionToolTip = new(
        "Взять панели нижнего ряда или витражи из текущего выделения Revit и заменить ими таблицу",
        "Take the bottom-row panels or curtain walls from the current Revit selection and replace the table with them");
    private static readonly LocalizedText RunButton = new("Заменить нижний ряд стенами", "Replace bottom row with walls");
    private static readonly LocalizedText RunToolTip = new(
        "Убрать нижний ряд панелей у витражей таблицы и заменить его стенами того же габарита",
        "Remove the bottom row of panels of the table's curtain walls and replace it with walls of the same size");
    private static readonly LocalizedText WorkflowHint = new(
        "Выделите панель нижнего ряда (или сам витраж) и нажмите «Взять выделение». «Заменить» убирает нижний ряд и строит стены; витраж уменьшается снизу на высоту панелей. Весь запуск — одна транзакция; ошибка на витраже откатывает только его шаги, витраж пропускается. Ctrl+Z отменяет весь запуск.",
        "Select a bottom-row panel (or the curtain wall itself) and press «Take selection». «Replace» removes the bottom row and builds walls; the curtain wall shrinks from the bottom by the panel height. The whole run is one transaction; an error rolls back only that curtain wall's steps and skips it. Ctrl+Z undoes the whole run.");
    private static readonly LocalizedText ColumnHostId = new("Витраж", "Curtain wall");
    private static readonly LocalizedText ColumnPanels = new("Панели низа", "Bottom panels");
    private static readonly LocalizedText ColumnPanelType = new("Тип панели", "Panel type");
    private static readonly LocalizedText ColumnLevel = new("Уровень", "Level");
    private static readonly LocalizedText ColumnWorkset = new("Рабочий набор", "Workset");
    private static readonly LocalizedText ColumnStatus = new("Статус", "Status");
    private static readonly LocalizedText EmptyTable = new(
        "Выделите панель нижнего ряда витража или сам витраж и нажмите «Взять выделение».",
        "Select a bottom-row panel of a curtain wall or the curtain wall itself and press «Take selection».");
    private static readonly LocalizedText NoSelection = new(
        "Ничего не выделено. Выделите панель нижнего ряда или витраж и нажмите «Взять выделение».",
        "Nothing is selected. Select a bottom-row panel or a curtain wall and press «Take selection».");
    private static readonly LocalizedText NoCurtainWallsSelected = new(
        "В выделении нет панелей витража или витражей (выбрано элементов: {0}).",
        "No curtain wall panels or curtain walls in the selection ({0} elements selected).");
    private static readonly LocalizedText SelectedSummary = new(
        "Виражей: {0}; готово к замене: {1}; пропущено: {2}.",
        "Curtain walls: {0}; ready: {1}; skipped: {2}.");
    private static readonly LocalizedText IgnoredSuffix = new(
        " Пропущено других элементов: {0}.",
        " Other elements skipped: {0}.");
    private static readonly LocalizedText NoDocument = new("Нет активного документа.", "No active document.");
    private static readonly LocalizedText DocumentChanged = new(
        "Активный документ сменился — список сброшен. Выделите панели и нажмите «Взять выделение».",
        "The active document changed — the list was cleared. Select panels and press «Take selection».");
    private static readonly LocalizedText DifferentDocument = new(
        "Активный документ сменился — замена отменена. Нажмите «Взять выделение».",
        "The active document changed — the replacement was cancelled. Press «Take selection».");
    private static readonly LocalizedText ReadOnlyDocument = new(
        "Документ открыт только для чтения — заменять панели стенами нельзя.",
        "The document is read-only — panels cannot be replaced with walls.");
    private static readonly LocalizedText SelectionFailed = new("Не удалось прочитать выделение: {0}", "Failed to read the selection: {0}");
    private static readonly LocalizedText RunFailed = new("Не удалось выполнить замену: {0}", "Failed to replace: {0}");
    private static readonly LocalizedText RunSummary = new("Обработано витражей: {0} из {1}.", "Curtain walls processed: {0} of {1}.");
    private static readonly LocalizedText ErrorSuffix = new(" Ошибок: {0}.", " Errors: {0}.");
    private static readonly LocalizedText WorksetSuffix = new(" Не выкуплено: {0}.", " Not checked out: {0}.");
    private static readonly LocalizedText NotFoundSuffix = new(" Не найдено: {0}.", " Not found: {0}.");
    private static readonly LocalizedText FirstError = new(" Первая ошибка: {0}", " First error: {0}");
    private static readonly LocalizedText FirstSkip = new(" Первая причина пропуска: {0}", " First skip reason: {0}");
    private static readonly LocalizedText SkippedWithReason = new("Пропуск: ({0})", "Skipped: ({0})");
    private static readonly LocalizedText ReadProgressTitle = new("Чтение выделения", "Reading selection");
    private static readonly LocalizedText RunProgressTitle = new("Замена нижнего ряда витражей", "Replacing the bottom-row panels");
    private static readonly LocalizedText ProgressReading = new("Чтение выделения…", "Reading selection…");
    private static readonly LocalizedText ProgressPreparing = new("Подготовка…", "Preparing…");
    private static readonly LocalizedText ProgressCurtainWall = new("Витраж {0}", "Curtain wall {0}");
    private static readonly LocalizedText ProgressDone = new("Готово", "Done");
    private static readonly LocalizedText NoValue = new("—", "—");
    private static readonly LocalizedText MixedTypes = new("разные типы", "mixed types");
    private static readonly LocalizedText StatusReady = new("Готов", "Ready");
    private static readonly LocalizedText StatusSkipped = new("Пропуск", "Skipped");
    private static readonly LocalizedText StatusDone = new("Готово", "Done");
    private static readonly LocalizedText StatusError = new("Ошибка", "Error");
    private static readonly LocalizedText StatusWorksetNotEditable = new("Набор не выкуплен", "Workset not checked out");
    private static readonly LocalizedText StatusNotFound = new("Не найден", "Not found");

    // Planner reasons.
    private static readonly LocalizedText NotCurtainWall = new(
        "Элемент не является витражом (системной стеной-витражом).",
        "The element is not a curtain wall.");
    private static readonly LocalizedText NoLevelOrGrid = new(
        "У витража нет уровня или схемы разрезки.",
        "The curtain wall has no level or curtain grid.");
    private static readonly LocalizedText NotStraight = new(
        "Витраж не прямой (ось витража не является отрезком).",
        "The curtain wall is not straight (its axis is not a line).");
    private static readonly LocalizedText NoExteriorSide = new(
        "Не удалось определить наружную сторону витража.",
        "The exterior side of the curtain wall could not be determined.");
    private static readonly LocalizedText NoBottomPanels = new(
        "В витраже не найден нижний ряд панелей целевого типа.",
        "No bottom row of target-type panels was found in the curtain wall.");
    private static readonly LocalizedText SelectedPanelNotBottom = new(
        "Выбранная панель не находится в нижнем ряду витража.",
        "The selected panel is not in the bottom row of the curtain wall.");
    private static readonly LocalizedText SelectedPanelNotTarget = new(
        "Тип выбранной панели «{0}» не совпадает с целевым «{1}».",
        "The selected panel type «{0}» does not match the target «{1}».");
    private static readonly LocalizedText MixedBottomTypes = new(
        "В нижнем ряду есть панели других типов: {0}.",
        "The bottom row contains panels of other types: {0}.");
    private static readonly LocalizedText WindowInBottom = new(
        "В нижнем ряду есть окна/двери — ряд нельзя убрать безопасно.",
        "The bottom row contains windows/doors — the row cannot be removed safely.");
    private static readonly LocalizedText WallPanelInBottom = new(
        "В нижнем ряду есть стены-панели — ряд нельзя убрать безопасно.",
        "The bottom row contains wall-panels — the row cannot be removed safely.");
    private static readonly LocalizedText TooFewGridLines = new(
        "У витража меньше двух горизонтальных линий сетки — нет ряда над нижним.",
        "The curtain wall has fewer than two horizontal grid lines — there is no row above the bottom one.");
    private static readonly LocalizedText PanelGeometryMissing = new(
        "У панели {0} нет габаритов в модели.",
        "Panel {0} has no bounding box in the model.");
    private static readonly LocalizedText PanelWidthMissing = new(
        "У панели {0} не удалось прочитать ширину.",
        "The width of panel {0} could not be read.");
    private static readonly LocalizedText PanelElevationsDiffer = new(
        "Панели нижнего ряда имеют разные отметки низа или верха.",
        "The bottom-row panels have different bottom or top elevations.");
    private static readonly LocalizedText PanelOffsetsDiffer = new(
        "Панели нижнего ряда смещены относительно оси витража по-разному.",
        "The bottom-row panels are offset from the curtain wall axis differently.");
    private static readonly LocalizedText BaseMismatch = new(
        "Низ витража не совпадает с низом панелей нижнего ряда.",
        "The curtain wall base does not match the bottom of the bottom-row panels.");
    private static readonly LocalizedText UnnamedGroup = new("без названия", "unnamed");
    private static readonly LocalizedText HostInGroup = new(
        "Витраж входит в группу «{0}» — плагин не изменяет экземпляры групп. Отредактируйте группу вручную или разгруппируйте экземпляр.",
        "The curtain wall belongs to group «{0}» — the plugin does not modify group instances. Edit the group manually or ungroup the instance.");
    private static readonly LocalizedText ElementInGroup = new(
        "Элемент {0} входит в группу «{1}» — плагин не изменяет экземпляры групп. Отредактируйте группу вручную или разгруппируйте экземпляр.",
        "Element {0} belongs to group «{1}» — the plugin does not modify group instances. Edit the group manually or ungroup the instance.");
    private static readonly LocalizedText HostTopTooLow = new(
        "Верх витража не выше нижнего ряда — уменьшать нечего.",
        "The curtain wall top is not above the bottom row — there is nothing to shorten.");
    private static readonly LocalizedText PanelGapOutOfRange = new(
        "Верх панели не примыкает к линии сетки: зазор {0} мм.",
        "The panel top does not meet the grid line: gap {0} mm.");
    private static readonly LocalizedText PanelTypeThicknessMissing = new(
        "У типа панели «{0}» нет толщины или она некорректна.",
        "The panel type «{0}» has no thickness or it is invalid.");
    private static readonly LocalizedText PanelTypeMaterialMissing = new(
        "У типа панели «{0}» нет материала.",
        "The panel type «{0}» has no material.");
    private static readonly LocalizedText BaseTypeMissing = new(
        "Не найден базовый тип стены «{0}» (запасные: {1}).",
        "The base wall type «{0}» was not found (fallbacks: {1}).");
    private static readonly LocalizedText BaseTypeLayers = new(
        "У базового типа стены «{0}» должна быть одна прослойка.",
        "The base wall type «{0}» must have a single layer.");
    private static readonly LocalizedText ExistingTypeMismatch = new(
        "Тип стены «{0}» уже есть, но его толщина или материал отличаются от панели.",
        "The wall type «{0}» already exists, but its thickness or material differs from the panel.");
    private static readonly LocalizedText AboveWallCountMismatch = new(
        "Над нижним рядом найдено стен-панелей: {0}, а панелей низа: {1}. Нужно ровно по одной на панель.",
        "Wall-panels above the bottom row: {0}, bottom panels: {1}. Exactly one per panel is required.");
    private static readonly LocalizedText AboveWallMismatch = new(
        "Стены-панели над нижним рядом не удалось однозначно сопоставить панелям низа.",
        "The wall-panels above the bottom row could not be matched one-to-one to the bottom panels.");
    private static readonly LocalizedText AboveWallNotStraight = new(
        "Стена-панель {0} над нижним рядом не имеет линейной оси.",
        "Wall-panel {0} above the bottom row has no straight axis.");
    private static readonly LocalizedText WindowInMergedCell = new(
        "В ячейке над нижним рядом есть окно/дверь — ряд нельзя убрать безопасно.",
        "The cell above the bottom row contains a window/door — the row cannot be removed safely.");
    private static readonly LocalizedText WallPanelInMergedCell = new(
        "В ячейке над нижним рядом есть дополнительные стены-панели — ряд нельзя убрать безопасно.",
        "The cell above the bottom row contains extra wall-panels — the row cannot be removed safely.");
    private static readonly LocalizedText ActionDone = new(
        "Витраж уменьшен на {0} мм; создано стен: {1}; панелей пересоздано: {2}.",
        "The curtain wall was shortened by {0} mm; walls created: {1}; panels recreated: {2}.");
    private static readonly LocalizedText TransactionFailed = new(
        "Revit отменил транзакцию — изменения не сохранены.",
        "Revit rolled back the transaction — no changes were saved.");
    private static readonly LocalizedText WorksetCheckoutFailed = new(
        "Не удалось выкупить рабочие наборы: {0}",
        "Failed to check out worksets: {0}");

    /// <summary>The «Витражи» tab title.</summary>
    public static string TabTitleText => T(Tab);

    /// <summary>The «Результаты» tab title.</summary>
    public static string ResultsTabTitleText => T(ResultsTab);

    /// <summary>The header of the result column of the «Результаты» tab.</summary>
    public static string ColumnResultText => T(ColumnResult);

    /// <summary>The summary format of the «Результаты» tab; processed, done and error counts are the arguments.</summary>
    public static string ResultsSummaryFormatText => T(ResultsSummary);

    /// <summary>The empty-results hint.</summary>
    public static string ResultsEmptyText => T(ResultsEmpty);

    /// <summary>The «Взять выделение» button label.</summary>
    public static string ReadSelectionButtonText => T(ReadSelectionButton);

    /// <summary>The tooltip of the «Взять выделение» button.</summary>
    public static string ReadSelectionToolTipText => T(ReadSelectionToolTip);

    /// <summary>The «Заменить нижний ряд стенами» button label.</summary>
    public static string RunButtonText => T(RunButton);

    /// <summary>The tooltip of the «Заменить нижний ряд стенами» button.</summary>
    public static string RunToolTipText => T(RunToolTip);

    /// <summary>The workflow hint shown next to the buttons.</summary>
    public static string WorkflowHintText => T(WorkflowHint);

    /// <summary>The header of the curtain wall id column.</summary>
    public static string ColumnHostIdText => T(ColumnHostId);

    /// <summary>The header of the bottom panels column.</summary>
    public static string ColumnPanelsText => T(ColumnPanels);

    /// <summary>The header of the panel type column.</summary>
    public static string ColumnPanelTypeText => T(ColumnPanelType);

    /// <summary>The header of the level column.</summary>
    public static string ColumnLevelText => T(ColumnLevel);

    /// <summary>The header of the workset column.</summary>
    public static string ColumnWorksetText => T(ColumnWorkset);

    /// <summary>The header of the row-status column.</summary>
    public static string ColumnStatusText => T(ColumnStatus);

    /// <summary>The empty-table hint.</summary>
    public static string EmptyTableText => T(EmptyTable);

    /// <summary>The status when nothing is selected in the model.</summary>
    public static string NoSelectionText => T(NoSelection);

    /// <summary>The status when the selection contains no curtain walls or panels.</summary>
    public static string NoCurtainWallsSelectedText => T(NoCurtainWallsSelected);

    /// <summary>The selection summary format; curtain wall, ready and skipped counts are the arguments.</summary>
    public static string SelectedSummaryFormatText => T(SelectedSummary);

    /// <summary>The suffix of the selection status with the skipped non-panel elements; the count is the argument.</summary>
    public static string IgnoredSuffixFormatText => T(IgnoredSuffix);

    /// <summary>The status when there is no active document.</summary>
    public static string NoDocumentText => T(NoDocument);

    /// <summary>The status when the active document changed while the window was open.</summary>
    public static string DocumentChangedText => T(DocumentChanged);

    /// <summary>The status when the run is refused because the active document changed since the selection was captured.</summary>
    public static string DifferentDocumentText => T(DifferentDocument);

    /// <summary>The status when the document is open read-only.</summary>
    public static string ReadOnlyDocumentText => T(ReadOnlyDocument);

    /// <summary>The format of an unexpected selection-read failure; the exception message is the argument.</summary>
    public static string SelectionFailedFormatText => T(SelectionFailed);

    /// <summary>The format of an unexpected run failure; the exception message is the argument.</summary>
    public static string RunFailedFormatText => T(RunFailed);

    /// <summary>The format of the run summary; done and attempted curtain wall counts are the arguments.</summary>
    public static string RunSummaryFormatText => T(RunSummary);

    /// <summary>The suffix of the run summary with the error count; the count is the argument.</summary>
    public static string ErrorSuffixFormatText => T(ErrorSuffix);

    /// <summary>The suffix of the run summary with the skipped-workset count; the count is the argument.</summary>
    public static string WorksetSuffixFormatText => T(WorksetSuffix);

    /// <summary>The suffix of the run summary with the missing-element count; the count is the argument.</summary>
    public static string NotFoundSuffixFormatText => T(NotFoundSuffix);

    /// <summary>The suffix of the run summary with the first error detail; the detail is the argument.</summary>
    public static string FirstErrorFormatText => T(FirstError);

    /// <summary>The suffix of the selection summary with the first skip reason; the reason is the argument.</summary>
    public static string FirstSkipFormatText => T(FirstSkip);

    /// <summary>The status-column text of a skipped row: «Пропуск: (причина)»; the reason is the argument.</summary>
    public static string SkippedWithReasonText(string reason) => F(T(SkippedWithReason), reason);

    /// <summary>The title of the progress window while the selection is being read.</summary>
    public static string ReadProgressTitleText => T(ReadProgressTitle);

    /// <summary>The title of the progress window while the bottom-row replacement is running.</summary>
    public static string RunProgressTitleText => T(RunProgressTitle);

    /// <summary>The progress message while the selection is being read.</summary>
    public static string ProgressReadingText => T(ProgressReading);

    /// <summary>The progress message while the service prepares the row list.</summary>
    public static string ProgressPreparingText => T(ProgressPreparing);

    /// <summary>The progress message with the id of the current curtain wall; the id is the argument.</summary>
    public static string ProgressCurtainWallText(long hostId) => F(T(ProgressCurtainWall), hostId);

    /// <summary>The final progress message after the run.</summary>
    public static string ProgressDoneText => T(ProgressDone);

    /// <summary>The dash shown when a cell has no value.</summary>
    public static string NoValueText => T(NoValue);

    /// <summary>The label shown when the bottom row has panels of several types.</summary>
    public static string MixedTypesText => T(MixedTypes);

    /// <summary>The localized status text of <paramref name="status" />.</summary>
    /// <param name="status">The row status.</param>
    public static string RowStatus(PanelToWallRowStatus status) => status switch
    {
        PanelToWallRowStatus.Ready => T(StatusReady),
        PanelToWallRowStatus.Skipped => T(StatusSkipped),
        PanelToWallRowStatus.Done => T(StatusDone),
        PanelToWallRowStatus.Error => T(StatusError),
        PanelToWallRowStatus.WorksetNotEditable => T(StatusWorksetNotEditable),
        PanelToWallRowStatus.NotFound => T(StatusNotFound),
        _ => status.ToString()
    };

    /// <summary>The status after a successful selection read, including skipped non-panel elements.</summary>
    /// <param name="selection">The captured selection.</param>
    public static string DescribeSelection(PanelToWallSelection selection)
    {
        if (selection.SelectedElementCount == 0) return NoSelectionText;
        if (selection.Rows.Count == 0)
            return F(NoCurtainWallsSelectedText, selection.SelectedElementCount);

        var ready = selection.Rows.Count(row => row.Status == PanelToWallRowStatus.Ready);
        var skipped = selection.Rows.Count(row => row.Status == PanelToWallRowStatus.Skipped);
        var message = F(SelectedSummaryFormatText, selection.Rows.Count, ready, skipped);
        if (selection.IgnoredElementCount > 0)
            message += F(IgnoredSuffixFormatText, selection.IgnoredElementCount);

        var firstSkip = selection.Rows
            .Where(row => row.Status == PanelToWallRowStatus.Skipped && !string.IsNullOrWhiteSpace(row.Detail))
            .Select(row => row.Detail.Trim())
            .FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(firstSkip))
            message += F(FirstSkipFormatText, firstSkip);

        return message;
    }

    public static string NotCurtainWallText => T(NotCurtainWall);
    public static string NoLevelOrGridText => T(NoLevelOrGrid);
    public static string NotStraightText => T(NotStraight);
    public static string NoExteriorSideText => T(NoExteriorSide);
    public static string NoBottomPanelsText => T(NoBottomPanels);
    public static string SelectedPanelNotBottomText => T(SelectedPanelNotBottom);
    public static string WindowInBottomText => T(WindowInBottom);
    public static string WallPanelInBottomText => T(WallPanelInBottom);
    public static string TooFewGridLinesText => T(TooFewGridLines);
    public static string PanelElevationsDifferText => T(PanelElevationsDiffer);
    public static string PanelOffsetsDifferText => T(PanelOffsetsDiffer);
    public static string BaseMismatchText => T(BaseMismatch);
    public static string UnnamedGroupText => T(UnnamedGroup);
    public static string HostInGroupText(string groupName) => F(T(HostInGroup), groupName);
    public static string ElementInGroupText(long elementId, string groupName) => F(T(ElementInGroup), elementId, groupName);
    public static string HostTopTooLowText => T(HostTopTooLow);
    public static string AboveWallMismatchText => T(AboveWallMismatch);
    public static string WindowInMergedCellText => T(WindowInMergedCell);
    public static string WallPanelInMergedCellText => T(WallPanelInMergedCell);
    public static string TransactionFailedText => T(TransactionFailed);

    public static string SelectedPanelNotTargetText(string typeName, string targetName) => F(T(SelectedPanelNotTarget), typeName, targetName);
    public static string MixedBottomTypesText(string types) => F(T(MixedBottomTypes), types);
    public static string PanelGeometryMissingText(long panelId) => F(T(PanelGeometryMissing), panelId);
    public static string PanelWidthMissingText(long panelId) => F(T(PanelWidthMissing), panelId);
    public static string PanelGapOutOfRangeText(double gapMm) => F(T(PanelGapOutOfRange), gapMm.ToString("0.###", CultureInfo.InvariantCulture));
    public static string PanelTypeThicknessMissingText(string typeName) => F(T(PanelTypeThicknessMissing), typeName);
    public static string PanelTypeMaterialMissingText(string typeName) => F(T(PanelTypeMaterialMissing), typeName);
    public static string BaseTypeMissingText(string name, string fallbackNames) => F(T(BaseTypeMissing), name, fallbackNames);
    public static string BaseTypeLayersText(string name) => F(T(BaseTypeLayers), name);
    public static string ExistingTypeMismatchText(string name) => F(T(ExistingTypeMismatch), name);
    public static string AboveWallCountMismatchText(int found, int expected) => F(T(AboveWallCountMismatch), found, expected);
    public static string AboveWallNotStraightText(long id) => F(T(AboveWallNotStraight), id);
    public static string ActionDoneText(double deltaMm, int walls, int panels) => F(T(ActionDone), deltaMm.ToString("0.###", CultureInfo.InvariantCulture), walls, panels);
    public static string WorksetCheckoutFailedText(string error) => F(T(WorksetCheckoutFailed), error);
}
