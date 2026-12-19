using System.Globalization;
using BimContour.Revit.RailingFlip.Models;
using BimContour.Revit.Ui.Localization;

namespace BimContour.Revit.RailingFlip.Localization;

/// <summary>
///     The module's user-visible texts in the two supported Revit UI languages. All strings stay
///     <see cref="LocalizedText" /> constants here; the properties resolve them against the session
///     language once at startup (<see cref="UseLanguage" />). The views bind the properties with
///     <c>x:Static</c>, so the DataGrid headers stay plain strings — the column filters, the width
///     persistence and the sort glyphs all require a string header.
/// </summary>
public static class RailingFlipText
{
    private static bool _isRussian = true;

    /// <summary>Remembers the session language; called once from the ribbon setup.</summary>
    /// <param name="isRussian">Whether the Revit UI language is Russian.</param>
    public static void UseLanguage(bool isRussian) => _isRussian = isRussian;

    private static string T(LocalizedText text) => text.Resolve(_isRussian);

    private static readonly LocalizedText Tab = new("Ограждения", "Railings");
    private static readonly LocalizedText ReadSelectionButton = new("Взять выделение", "Take selection");
    private static readonly LocalizedText ReadSelectionToolTip = new(
        "Взять ограждения из текущего выделения Revit и заменить ими таблицу",
        "Take the railings from the current Revit selection and replace the table with them");
    private static readonly LocalizedText FlipButton = new("Перевернуть траекторию на 180°", "Flip trajectory 180°");
    private static readonly LocalizedText FlipToolTip = new(
        "Развернуть линию эскиза траектории всех ограждений из таблицы на 180° одной транзакцией",
        "Turn the trajectory sketch line of every railing in the table by 180° in one transaction");
    private static readonly LocalizedText WorkflowHint = new(
        "Выделите нужные ограждения на виде и нажмите «Взять выделение». «Перевернуть» разворачивает линию эскиза траектории на 180°; Ctrl+Z отменяет весь прогон.",
        "Select the railings in the view and press «Take selection». «Flip» turns the trajectory sketch line by 180°; Ctrl+Z undoes the whole run.");
    private static readonly LocalizedText ColumnId = new("ИД", "Id");
    private static readonly LocalizedText ColumnType = new("Тип", "Type");
    private static readonly LocalizedText ColumnLevel = new("Уровень", "Level");
    private static readonly LocalizedText ColumnWorkset = new("Рабочий набор", "Workset");
    private static readonly LocalizedText ColumnStatus = new("Статус", "Status");
    private static readonly LocalizedText EmptyTable = new(
        "Выделите ограждения на виде и нажмите «Взять выделение».",
        "Select railings in the view and press «Take selection».");
    private static readonly LocalizedText NoSelection = new(
        "Ничего не выделено. Выделите ограждения на виде и нажмите «Взять выделение».",
        "Nothing is selected. Select railings in the view and press «Take selection».");
    private static readonly LocalizedText NoRailingsSelected = new(
        "В выделении нет ограждений (выбрано элементов: {0}). Выделите элементы категории «Ограждение».",
        "No railings in the selection ({0} elements selected). Select elements of the «Railing» category.");
    private static readonly LocalizedText SelectedSummary = new("Выбрано ограждений: {0}.", "Railings selected: {0}.");
    private static readonly LocalizedText IgnoredSuffix = new(
        " Пропущено других элементов: {0}.",
        " Other elements skipped: {0}.");
    private static readonly LocalizedText NoDocument = new("Нет активного документа.", "No active document.");
    private static readonly LocalizedText DocumentChanged = new(
        "Активный документ сменился — список сброшен. Выделите ограждения и нажмите «Взять выделение».",
        "The active document changed — the list was cleared. Select railings and press «Take selection».");
    private static readonly LocalizedText DifferentDocument = new(
        "Активный документ сменился — разворот отменён. Нажмите «Взять выделение».",
        "The active document changed — the turn was cancelled. Press «Take selection».");
    private static readonly LocalizedText ReadOnlyDocument = new(
        "Документ открыт только для чтения — разворачивать траектории ограждений нельзя.",
        "The document is read-only — railing trajectories cannot be turned.");
    private static readonly LocalizedText SelectionFailed = new(
        "Не удалось прочитать выделение: {0}",
        "Failed to read the selection: {0}");
    private static readonly LocalizedText FlipFailed = new("Не удалось развернуть: {0}", "Failed to turn: {0}");
    private static readonly LocalizedText FlipSummary = new("Развёрнуто: {0} из {1}.", "Turned: {0} of {1}.");
    private static readonly LocalizedText ErrorSuffix = new(" Ошибок: {0}.", " Errors: {0}.");
    private static readonly LocalizedText WorksetSuffix = new(
        " Не выкуплено: {0}.",
        " Not checked out: {0}.");
    private static readonly LocalizedText NotFoundSuffix = new(" Не найдено: {0}.", " Not found: {0}.");
    private static readonly LocalizedText FirstError = new(" Первая ошибка: {0}", " First error: {0}");
    private static readonly LocalizedText TransactionRolledBack = new(
        "Revit отменил транзакцию разворота — изменения не сохранены.",
        "Revit rolled back the turn transaction — no changes were saved.");
    private static readonly LocalizedText NoValue = new("—", "—");
    private static readonly LocalizedText NoTrajectory = new(
        "У ограждения нет траектории (линии эскиза).",
        "The railing has no trajectory (sketch line).");
    private static readonly LocalizedText StatusDone = new("Готово", "Done");
    private static readonly LocalizedText StatusError = new("Ошибка", "Error");
    private static readonly LocalizedText StatusWorksetNotEditable = new(
        "Набор не выкуплен",
        "Workset not checked out");
    private static readonly LocalizedText StatusNotFound = new("Не найден", "Not found");

    /// <summary>The «Ограждения» tab title.</summary>
    public static string TabTitleText => T(Tab);

    /// <summary>The «Взять выделение» button label.</summary>
    public static string ReadSelectionButtonText => T(ReadSelectionButton);

    /// <summary>The tooltip of the «Взять выделение» button.</summary>
    public static string ReadSelectionToolTipText => T(ReadSelectionToolTip);

    /// <summary>The «Перевернуть траекторию на 180°» button label.</summary>
    public static string FlipButtonText => T(FlipButton);

    /// <summary>The tooltip of the «Перевернуть траекторию на 180°» button.</summary>
    public static string FlipToolTipText => T(FlipToolTip);

    /// <summary>The workflow hint shown next to the buttons.</summary>
    public static string WorkflowHintText => T(WorkflowHint);

    /// <summary>The header of the element-id column.</summary>
    public static string ColumnIdText => T(ColumnId);

    /// <summary>The header of the railing-type column.</summary>
    public static string ColumnTypeText => T(ColumnType);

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

    /// <summary>The format of the status when the selection contains no railings; the selected element count is the argument.</summary>
    public static string NoRailingsSelectedFormatText => T(NoRailingsSelected);

    /// <summary>The format of the status after capturing the selection; the railing count is the argument.</summary>
    public static string SelectedSummaryFormatText => T(SelectedSummary);

    /// <summary>The suffix of the selection status with the skipped non-railing elements; the count is the argument.</summary>
    public static string IgnoredSuffixFormatText => T(IgnoredSuffix);

    /// <summary>The status when there is no active document.</summary>
    public static string NoDocumentText => T(NoDocument);

    /// <summary>The status when the active document changed while the window was open.</summary>
    public static string DocumentChangedText => T(DocumentChanged);

    /// <summary>The status when the flip is refused because the active document changed since the selection was captured.</summary>
    public static string DifferentDocumentText => T(DifferentDocument);

    /// <summary>The status when the document is open read-only.</summary>
    public static string ReadOnlyDocumentText => T(ReadOnlyDocument);

    /// <summary>The format of an unexpected selection-read failure; the exception message is the argument.</summary>
    public static string SelectionFailedFormatText => T(SelectionFailed);

    /// <summary>The format of an unexpected flip failure; the exception message is the argument.</summary>
    public static string FlipFailedFormatText => T(FlipFailed);

    /// <summary>The format of the flip summary; flipped and total railing counts are the arguments.</summary>
    public static string FlipSummaryFormatText => T(FlipSummary);

    /// <summary>The suffix of the flip summary with the error count; the count is the argument.</summary>
    public static string ErrorSuffixFormatText => T(ErrorSuffix);

    /// <summary>The suffix of the flip summary with the skipped-workset count; the count is the argument.</summary>
    public static string WorksetSuffixFormatText => T(WorksetSuffix);

    /// <summary>The suffix of the flip summary with the missing-element count; the count is the argument.</summary>
    public static string NotFoundSuffixFormatText => T(NotFoundSuffix);

    /// <summary>The suffix of the flip summary with the first error detail; the detail is the argument.</summary>
    public static string FirstErrorFormatText => T(FirstError);

    /// <summary>The status when Revit rolled the flip transaction back without an API message.</summary>
    public static string TransactionRolledBackText => T(TransactionRolledBack);

    /// <summary>The dash shown when a cell has no value.</summary>
    public static string NoValueText => T(NoValue);

    /// <summary>The status when the railing has no readable trajectory sketch line.</summary>
    public static string NoTrajectoryText => T(NoTrajectory);

    /// <summary>The localized status text of <paramref name="status" />.</summary>
    /// <param name="status">The row status.</param>
    public static string RowStatus(RailingRowStatus status) => status switch
    {
        RailingRowStatus.Pending => "—",
        RailingRowStatus.Done => T(StatusDone),
        RailingRowStatus.Error => T(StatusError),
        RailingRowStatus.WorksetNotEditable => T(StatusWorksetNotEditable),
        RailingRowStatus.NotFound => T(StatusNotFound),
        _ => status.ToString()
    };

    /// <summary>The status after a successful selection capture, including skipped non-railing elements.</summary>
    /// <param name="selection">The captured selection.</param>
    public static string DescribeSelection(RailingSelection selection)
    {
        if (selection.SelectedElementCount == 0) return NoSelectionText;
        if (selection.Rows.Count == 0)
            return string.Format(CultureInfo.CurrentCulture, NoRailingsSelectedFormatText, selection.SelectedElementCount);

        var message = string.Format(CultureInfo.CurrentCulture, SelectedSummaryFormatText, selection.Rows.Count);
        if (selection.IgnoredElementCount > 0)
            message += string.Format(CultureInfo.CurrentCulture, IgnoredSuffixFormatText, selection.IgnoredElementCount);

        return message;
    }
}
