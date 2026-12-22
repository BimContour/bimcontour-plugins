using System.Globalization;
using BimContour.Revit.CurtainWallRounding.Core.Planning;
using BimContour.Revit.CurtainWallRounding.Models;
using BimContour.Revit.Ui.Localization;

namespace BimContour.Revit.CurtainWallRounding.Localization;

/// <summary>
///     The module's user-visible texts in the two supported Revit UI languages. The XAML binds the
///     properties with <c>x:Static</c>; the view models call the helper methods for row statuses and
///     run summaries.
/// </summary>
public static class CurtainWallRoundingText
{
    private static bool _isRussian = true;

    /// <summary>Remembers the session language; called once from the ribbon setup.</summary>
    /// <param name="isRussian">Whether the Revit UI language is Russian.</param>
    public static void UseLanguage(bool isRussian) => _isRussian = isRussian;

    private static string T(LocalizedText text) => text.Resolve(_isRussian);

    private static readonly LocalizedText TabSetup = new("Округление", "Rounding");
    private static readonly LocalizedText TabResults = new("Результаты", "Results");
    private static readonly LocalizedText ColumnId = new("ИД", "Id");
    private static readonly LocalizedText ColumnLevel = new("Уровень", "Level");
    private static readonly LocalizedText ColumnType = new("Тип витража", "Curtain wall type");
    private static readonly LocalizedText ColumnOriginal = new("Длина до, мм", "Length before, mm");
    private static readonly LocalizedText ColumnTarget = new("Длина после, мм", "Length after, mm");
    private static readonly LocalizedText ColumnDelta = new("Изменение, мм", "Change, mm");
    private static readonly LocalizedText ColumnStatus = new("Статус", "Status");
    private static readonly LocalizedText ColumnDetail = new("Сообщение", "Message");
    private static readonly LocalizedText PageTitle = new("Длина витража", "Curtain wall length");
    private static readonly LocalizedText ShortDescription = new(
        "Кратность — 5 мм. Меняется длина линии расположения (LocationCurve); тип, высота и панели витража сохраняются.",
        "Step — 5 mm. The location line (LocationCurve) length changes; the wall type, height and panels stay.");
    private static readonly LocalizedText PageDescription = new(
        "Длина витража — длина линии расположения стены-витража (LocationCurve; в спецификации это поле «Длина»). Плагин сдвигает конец линии, чтобы длина стала кратной 5 мм. Высота, тип и панели витража не заменяются; витражи, длина которых уже кратна 5 мм, не трогаются.",
        "The curtain wall length is the length of the wall location line (LocationCurve; the «Длина» field in a schedule). The plugin moves the line end so that the length becomes a multiple of 5 mm. Height, type and panels are not replaced; walls whose length is already a multiple of 5 mm are left alone.");
    private static readonly LocalizedText SettingsTitle = new("Параметры округления", "Rounding settings");
    private static readonly LocalizedText DirectionLabel = new("Округлить длину:", "Round length:");
    private static readonly LocalizedText DirectionHint = new(
        "До ближайшего кратного 5: 528,94 → 530, 751,04 → 750. Вверх: 528,94 → 530. Вниз: 528,94 → 525.",
        "Nearest multiple of 5: 528.94 → 530, 751.04 → 750. Up: 528.94 → 530. Down: 528.94 → 525.");
    private static readonly LocalizedText DirectionNearest = new("До ближайшего кратного 5", "Nearest multiple of 5");
    private static readonly LocalizedText DirectionUp = new("Вверх, до следующего кратного 5", "Up to the next multiple of 5");
    private static readonly LocalizedText DirectionDown = new("Вниз, до предыдущего кратного 5", "Down to the previous multiple of 5");
    private static readonly LocalizedText AnchorLabel = new("Неподвижная часть:", "Remains in place:");
    private static readonly LocalizedText AnchorHint = new(
        "Автоматически: сначала фиксируется начало и сдвигается конец; если Revit вернул прежнюю длину из-за ограничений, прогон повторяется с фиксированным концом. При ручном выборе неудачное изменение откатывается и попадает в ошибки.",
        "Automatic: first the start is fixed and the end moves; if a constraint makes Revit keep the old length, the run retries with the end fixed. With a manual choice a failed change is reverted and reported as an error.");
    private static readonly LocalizedText AnchorAuto = new("Автоматически — свободный конец", "Automatic — free end");
    private static readonly LocalizedText AnchorStart = new("Начало линии", "Start of line");
    private static readonly LocalizedText AnchorEnd = new("Конец линии", "End of line");
    private static readonly LocalizedText AnchorCenter = new("Середина линии", "Middle of line");
    private static readonly LocalizedText ScopeLabel = new("Какие витражи:", "Curtain walls:");
    private static readonly LocalizedText ScopeHint = new(
        "Для «Только выделенные» выделите стены-витражи на виде перед нажатием «Рассчитать». Панели и импосты витража не считаются витражами.",
        "For «Selected only», select curtain walls in a view before pressing «Calculate». Curtain panels and mullions are not curtain walls.");
    private static readonly LocalizedText ScopeAll = new("Все витражи документа", "All curtain walls of the document");
    private static readonly LocalizedText ScopeSelection = new("Только выделенные в модели", "Only selected in the model");
    private static readonly LocalizedText CalculateButton = new("Рассчитать", "Calculate");
    private static readonly LocalizedText CalculateToolTip = new(
        "Прочитать длины витражей и показать план округления без изменения модели",
        "Read the curtain wall lengths and show the rounding plan without changing the model");
    private static readonly LocalizedText ApplyButton = new("Округлить", "Round");
    private static readonly LocalizedText ApplyToolTip = new(
        "Изменить длину всех запланированных витражей одной операцией; Ctrl+Z отменяет весь прогон",
        "Change the length of every planned curtain wall in one operation; Ctrl+Z undoes the whole run");
    private static readonly LocalizedText WorkflowHint = new(
        "Сначала нажмите «Рассчитать» и проверьте таблицу «Результаты». «Округлить» меняет геометрию всех запланированных витражей одной операцией — Ctrl+Z отменяет её целиком.",
        "First press «Calculate» and check the «Results» table. «Round» changes the geometry of every planned curtain wall in one operation — Ctrl+Z undoes the whole run.");
    private static readonly LocalizedText EmptyTable = new(
        "Нажмите «Рассчитать» на вкладке «Округление», чтобы увидеть длины витражей.",
        "Press «Calculate» on the «Rounding» tab to see the curtain wall lengths.");

    private static readonly LocalizedText StatusPlanned = new("Будет округлено", "Will round");
    private static readonly LocalizedText StatusAlreadyMultiple = new("Кратно 5", "Multiple of 5");
    private static readonly LocalizedText StatusUnsupported = new("Пропущен", "Skipped");
    private static readonly LocalizedText StatusRounded = new("Округлено", "Rounded");
    private static readonly LocalizedText StatusError = new("Ошибка", "Error");
    private static readonly LocalizedText StatusWorkset = new("Набор не выкуплен", "Workset not checked out");
    private static readonly LocalizedText StatusNotFound = new("Не найден", "Not found");

    private static readonly LocalizedText SkipNotStraight = new(
        "Только прямые витражи: линия расположения не является отрезком.",
        "Straight curtain walls only: the location line is not a line segment.");
    private static readonly LocalizedText SkipInvalidLength = new(
        "Не удалось прочитать длину витража.",
        "The curtain wall length could not be read.");
    private static readonly LocalizedText SkipNonPositiveTarget = new(
        "Округление даёт нулевую или отрицательную длину — витраж пропущен.",
        "Rounding would give a zero or negative length — the wall is skipped.");

    private static readonly LocalizedText PlanSummaryFormat = new(
        "Витражи: {0}. Будет округлено: {1}, без изменений: {2}, пропущено: {3}.",
        "Curtain walls: {0}. Will round: {1}, unchanged: {2}, skipped: {3}.");
    private static readonly LocalizedText SelectionNoteFormat = new(
        "В выделении: элементов {0}, из них витражей {1}, прочих {2}.",
        "Selection: {0} elements, {1} curtain walls, {2} other.");
    private static readonly LocalizedText RunSummary = new("Округлено: {0} из {1}.", "Rounded: {0} of {1}.");
    private static readonly LocalizedText RunErrorSuffix = new(" Ошибок: {0}.", " Errors: {0}.");
    private static readonly LocalizedText RunWorksetSuffix = new(" Не выкуплено: {0}.", " Not checked out: {0}.");
    private static readonly LocalizedText RunNotFoundSuffix = new(" Не найдено: {0}.", " Not found: {0}.");
    private static readonly LocalizedText RunUnchangedSuffix = new(" Без изменений: {0}.", " Unchanged: {0}.");
    private static readonly LocalizedText RunSkippedSuffix = new(" Пропущено: {0}.", " Skipped: {0}.");

    private static readonly LocalizedText ProgressTitle = new("Округление длины витражей", "Curtain wall length rounding");
    private static readonly LocalizedText ProgressPreparing = new("Подготовка…", "Preparing…");
    private static readonly LocalizedText ProgressRounding = new("Округление витражей…", "Rounding curtain walls…");
    private static readonly LocalizedText ProgressCommitting = new("Фиксация изменений…", "Committing changes…");
    private static readonly LocalizedText ProgressVerifying = new("Проверка результата…", "Verifying the result…");
    private static readonly LocalizedText CalcStatus = new("Расчёт длин витражей…", "Reading curtain wall lengths…");
    private static readonly LocalizedText ApplyStatus = new("Округление длин витражей…", "Rounding curtain wall lengths…");

    private static readonly LocalizedText NoDocument = new("Нет активного документа.", "There is no active document.");
    private static readonly LocalizedText DocumentChanged = new(
        "Активный документ сменился — нажмите «Рассчитать» заново.",
        "The active document changed — press «Calculate» again.");
    private static readonly LocalizedText ReadOnlyDocument = new(
        "Документ открыт только для чтения — изменять длины витражей нельзя.",
        "The document is read-only — curtain wall lengths cannot be changed.");
    private static readonly LocalizedText TransactionFailed = new(
        "Revit отменил транзакцию — длины витражей не изменены.",
        "Revit rolled back the transaction — the curtain wall lengths were not changed.");
    private static readonly LocalizedText FailedFormat = new("Не удалось выполнить: {0}", "Failed to run: {0}");
    private static readonly LocalizedText SettingsChanged = new(
        "Настройки изменились — нажмите «Рассчитать» заново.",
        "Settings changed — press «Calculate» again.");
    private static readonly LocalizedText StaleLengthFormat = new(
        "Длина витража изменилась после расчёта (сейчас {0} мм) — нажмите «Рассчитать» заново.",
        "The curtain wall length changed after the calculation (now {0} mm) — press «Calculate» again.");
    private static readonly LocalizedText WallNotFound = new(
        "Витраж не найден в документе (возможно, удалён).",
        "The curtain wall was not found in the document (it may have been deleted).");
    private static readonly LocalizedText CurveNotLine = new(
        "Линия расположения витража больше не прямолинейна.",
        "The curtain wall location line is no longer straight.");
    private static readonly LocalizedText RoundingNotAppliedFormat = new(
        "Revit сохранил длину {0} мм вместо {1} мм — ограничения геометрии витража.",
        "Revit kept the length {0} mm instead of {1} mm — curtain wall geometry constraints.");

    /// <summary>The «Округление» tab title.</summary>
    public static string TabSetupTitleText => T(TabSetup);

    /// <summary>The «Результаты» tab title.</summary>
    public static string TabResultsTitleText => T(TabResults);

    /// <summary>The element id column header.</summary>
    public static string ColumnIdText => T(ColumnId);

    /// <summary>The level column header.</summary>
    public static string ColumnLevelText => T(ColumnLevel);

    /// <summary>The curtain wall type column header.</summary>
    public static string ColumnTypeText => T(ColumnType);

    /// <summary>The source length column header.</summary>
    public static string ColumnOriginalText => T(ColumnOriginal);

    /// <summary>The target length column header.</summary>
    public static string ColumnTargetText => T(ColumnTarget);

    /// <summary>The change column header.</summary>
    public static string ColumnDeltaText => T(ColumnDelta);

    /// <summary>The row status column header.</summary>
    public static string ColumnStatusText => T(ColumnStatus);

    /// <summary>The detail column header.</summary>
    public static string ColumnDetailText => T(ColumnDetail);

    /// <summary>The explanatory paragraph at the top of the «Округление» tab.</summary>
    public static string PageDescriptionText => T(PageDescription);

    /// <summary>The title of the explanatory block at the top of the «Округление» tab.</summary>
    public static string PageTitleText => T(PageTitle);

    /// <summary>The one-line description shown in the explanatory block.</summary>
    public static string ShortDescriptionText => T(ShortDescription);

    /// <summary>The rounding settings block title.</summary>
    public static string SettingsTitleText => T(SettingsTitle);

    /// <summary>The label of the rounding direction selector.</summary>
    public static string DirectionLabelText => T(DirectionLabel);

    /// <summary>The hint of the rounding direction selector.</summary>
    public static string DirectionHintText => T(DirectionHint);

    /// <summary>The nearest multiple option label.</summary>
    public static string DirectionNearestText => T(DirectionNearest);

    /// <summary>The round-up option label.</summary>
    public static string DirectionUpText => T(DirectionUp);

    /// <summary>The round-down option label.</summary>
    public static string DirectionDownText => T(DirectionDown);

    /// <summary>The label of the anchor selector.</summary>
    public static string AnchorLabelText => T(AnchorLabel);

    /// <summary>The hint of the anchor selector.</summary>
    public static string AnchorHintText => T(AnchorHint);

    /// <summary>The automatic anchor option label.</summary>
    public static string AnchorAutoText => T(AnchorAuto);

    /// <summary>The start-anchor option label.</summary>
    public static string AnchorStartText => T(AnchorStart);

    /// <summary>The end-anchor option label.</summary>
    public static string AnchorEndText => T(AnchorEnd);

    /// <summary>The center-anchor option label.</summary>
    public static string AnchorCenterText => T(AnchorCenter);

    /// <summary>The label of the scope selector.</summary>
    public static string ScopeLabelText => T(ScopeLabel);

    /// <summary>The hint of the scope selector.</summary>
    public static string ScopeHintText => T(ScopeHint);

    /// <summary>The whole-document scope option label.</summary>
    public static string ScopeAllText => T(ScopeAll);

    /// <summary>The selection-only scope option label.</summary>
    public static string ScopeSelectionText => T(ScopeSelection);

    /// <summary>The «Рассчитать» button label.</summary>
    public static string CalculateButtonText => T(CalculateButton);

    /// <summary>The tooltip of the «Рассчитать» button.</summary>
    public static string CalculateToolTipText => T(CalculateToolTip);

    /// <summary>The «Округлить» button label.</summary>
    public static string ApplyButtonText => T(ApplyButton);

    /// <summary>The tooltip of the «Округлить» button.</summary>
    public static string ApplyToolTipText => T(ApplyToolTip);

    /// <summary>The workflow hint next to the buttons.</summary>
    public static string WorkflowHintText => T(WorkflowHint);

    /// <summary>The overlay text of an empty results table.</summary>
    public static string EmptyTableText => T(EmptyTable);

    /// <summary>The progress window title.</summary>
    public static string ProgressWindowTitleText => T(ProgressTitle);

    /// <summary>The progress message before the scan starts.</summary>
    public static string ProgressPreparingText => T(ProgressPreparing);

    /// <summary>The progress message while curve endpoints are built.</summary>
    public static string ProgressRoundingText => T(ProgressRounding);

    /// <summary>The progress message before the transaction commit.</summary>
    public static string ProgressCommittingText => T(ProgressCommitting);

    /// <summary>The progress message while the committed lengths are verified.</summary>
    public static string ProgressVerifyingText => T(ProgressVerifying);

    /// <summary>The status line while the scan runs.</summary>
    public static string CalculatingStatusText => T(CalcStatus);

    /// <summary>The status line while the rounding runs.</summary>
    public static string ApplyingStatusText => T(ApplyStatus);

    /// <summary>The error shown when there is no active document.</summary>
    public static string NoDocumentText => T(NoDocument);

    /// <summary>The error shown when the active document changed after the calculation.</summary>
    public static string DocumentChangedText => T(DocumentChanged);

    /// <summary>The error shown for a read-only document.</summary>
    public static string ReadOnlyDocumentText => T(ReadOnlyDocument);

    /// <summary>The fallback message of a rolled-back transaction.</summary>
    public static string TransactionFailedText => T(TransactionFailed);

    /// <summary>The format of an unexpected failure message.</summary>
    public static string FailedFormatText => T(FailedFormat);

    /// <summary>The message shown when a settings change invalidated the plan.</summary>
    public static string SettingsChangedText => T(SettingsChanged);

    /// <summary>The format of the stale-length error.</summary>
    public static string StaleLengthFormatText => T(StaleLengthFormat);

    /// <summary>The error detail of an element that no longer resolves to a curtain wall.</summary>
    public static string WallNotFoundText => T(WallNotFound);

    /// <summary>The error detail of a curtain wall whose location curve is no longer a line.</summary>
    public static string CurveNotLineText => T(CurveNotLine);

    /// <summary>The format of the error after a rounding attempt that Revit did not apply.</summary>
    public static string RoundingNotAppliedFormatText => T(RoundingNotAppliedFormat);

    /// <summary>The localized label of a row status.</summary>
    public static string StatusLabel(RoundingRowStatus status) => status switch
    {
        RoundingRowStatus.Planned => T(StatusPlanned),
        RoundingRowStatus.AlreadyMultiple => T(StatusAlreadyMultiple),
        RoundingRowStatus.Unsupported => T(StatusUnsupported),
        RoundingRowStatus.Rounded => T(StatusRounded),
        RoundingRowStatus.Error => T(StatusError),
        RoundingRowStatus.WorksetNotEditable => T(StatusWorkset),
        RoundingRowStatus.NotFound => T(StatusNotFound),
        _ => status.ToString()
    };

    /// <summary>The localized explanation of a skipped row.</summary>
    public static string SkipReasonLabel(RoundingSkipReason reason) => reason switch
    {
        RoundingSkipReason.NotStraight => T(SkipNotStraight),
        RoundingSkipReason.InvalidLength => T(SkipInvalidLength),
        RoundingSkipReason.NonPositiveTarget => T(SkipNonPositiveTarget),
        _ => string.Empty
    };

    /// <summary>The summary line of a plan: totals, planned changes and skips.</summary>
    public static string PlanSummary(int total, int toRound, int unchanged, int skipped) =>
        string.Format(CultureInfo.CurrentCulture, T(PlanSummaryFormat), total, toRound, unchanged, skipped);

    /// <summary>The note about the selection counters appended to a selection-scoped plan summary.</summary>
    public static string SelectionNote(int selected, int curtainWalls, int ignored) =>
        string.Format(CultureInfo.CurrentCulture, T(SelectionNoteFormat), selected, curtainWalls, ignored);

    /// <summary>The summary line of a rounding run: what actually happened after the commit.</summary>
    public static string BuildRunSummary(
        int rounded,
        int attempted,
        int errors,
        int worksets,
        int notFound,
        int unchanged,
        int skipped)
    {
        var message = string.Format(CultureInfo.CurrentCulture, T(RunSummary), rounded, attempted);
        if (errors > 0) message += string.Format(CultureInfo.CurrentCulture, T(RunErrorSuffix), errors);
        if (worksets > 0) message += string.Format(CultureInfo.CurrentCulture, T(RunWorksetSuffix), worksets);
        if (notFound > 0) message += string.Format(CultureInfo.CurrentCulture, T(RunNotFoundSuffix), notFound);
        if (unchanged > 0) message += string.Format(CultureInfo.CurrentCulture, T(RunUnchangedSuffix), unchanged);
        if (skipped > 0) message += string.Format(CultureInfo.CurrentCulture, T(RunSkippedSuffix), skipped);
        return message;
    }
}
