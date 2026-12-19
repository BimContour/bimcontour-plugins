using System;
using System.Text;
using BimContour.Revit.StubCode.Core.Definitions;
using BimContour.Revit.StubCode.Core.Planning;

namespace BimContour.Revit.StubCode.Core.Results;

/// <summary>
///     User-facing Russian texts of «Элементы без геометрии»: the status and reason labels of the results table
///     and the one-line summaries of the check and of the run. Kept in the domain, so the wording is
///     unit tested once instead of being scattered over the view models.
/// </summary>
public static class StubCodeText
{
    /// <summary>The Russian label of a result status.</summary>
    /// <param name="status">The result status.</param>
    /// <returns>The user-facing label.</returns>
    public static string StatusLabel(StubResultStatus status) => status switch
    {
        StubResultStatus.Written => "Записано в тип",
        StubResultStatus.Overwritten => "Перезаписано",
        StubResultStatus.Unchanged => "Без изменений",
        StubResultStatus.KeepExisting => "Код уже заполнен",
        StubResultStatus.ReadOnly => "Только чтение",
        StubResultStatus.MissingParameter => "Нет параметра типа",
        StubResultStatus.Failed => "Ошибка",
        _ => "Неизвестно"
    };

    /// <summary>The Russian label of a plan action.</summary>
    /// <param name="action">The plan action.</param>
    /// <returns>The user-facing label.</returns>
    public static string PlanActionLabel(StubPlanAction action) => action switch
    {
        StubPlanAction.Write => "Будет записано",
        StubPlanAction.Overwrite => "Будет перезаписано",
        StubPlanAction.Unchanged => "Без изменений",
        StubPlanAction.KeepExisting => "Код уже заполнен",
        StubPlanAction.ReadOnly => "Только чтение",
        _ => "Неизвестно"
    };

    /// <summary>The Russian label of an empty-element reason.</summary>
    /// <param name="reason">The empty-element reason.</param>
    /// <returns>The user-facing label.</returns>
    public static string ReasonLabel(EmptyElementReason reason) => reason switch
    {
        EmptyElementReason.NotVisibleIn3D => "Не отображается в 3D",
        _ => "Неизвестно"
    };

    /// <summary>
    ///     The one-line summary of the check: what the scan looked at and what the plan will do. Shown
    ///     on the «Настройка» tab after «Проверить».
    /// </summary>
    /// <param name="plan">The plan built from the scan.</param>
    /// <returns>The summary line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan" /> is <see langword="null" />.</exception>
    public static string PlanSummary(StubCodePlan plan)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));

        var builder = new StringBuilder();
        AppendScanCounters(builder, plan.Scan);
        builder.Append(" Подходит элементов: ").Append(plan.Elements);
        builder.Append(", типов: ").Append(plan.Types);
        builder.Append(": будет записано ").Append(plan.WriteElements);
        builder.Append(" элем. (").Append(plan.WriteTypes).Append(" тип.)");
        builder.Append(", будет перезаписано ").Append(plan.OverwriteElements);
        builder.Append(", без изменений ").Append(plan.UnchangedElements);
        builder.Append(", код уже заполнен ").Append(plan.KeepExistingElements);
        builder.Append(", только чтение ").Append(plan.ReadOnlyElements).Append('.');
        return builder.ToString();
    }

    /// <summary>
    ///     The one-line summary of the run: what the scan looked at and what the write did. Shown on the
    ///     «Результаты» tab after «Записать код».
    /// </summary>
    /// <param name="result">The finished run.</param>
    /// <returns>The summary line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="result" /> is <see langword="null" />.</exception>
    public static string RunSummary(StubRunResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));

        var summary = result.Summary;
        var builder = new StringBuilder();
        AppendScanCounters(builder, result.Plan.Scan);
        builder.Append(" Записано: ").Append(summary.WrittenElements);
        builder.Append(" элем. (").Append(summary.WrittenTypes).Append(" тип.)");
        builder.Append(", перезаписано: ").Append(summary.OverwrittenElements);
        builder.Append(" (").Append(summary.OverwrittenTypes).Append(" тип.)");
        builder.Append(", без изменений: ").Append(summary.UnchangedElements);
        builder.Append(", код уже заполнен: ").Append(summary.KeepExistingElements);
        builder.Append(", только чтение: ").Append(summary.ReadOnlyElements);
        builder.Append(", нет параметра типа: ").Append(summary.MissingParameterElements);
        builder.Append(", ошибок: ").Append(summary.FailedElements).Append('.');
        return builder.ToString();
    }

    private static void AppendScanCounters(StringBuilder builder, Scanning.StubScanResult scan)
    {
        builder.Append("Проверено элементов: ").Append(scan.ElementsScanned);
        builder.Append(", без типа: ").Append(scan.ElementsWithoutType);
        builder.Append(", без параметра кода: ").Append(scan.ElementsWithoutParameter);
        builder.Append(", геометрия не прочитана: ").Append(scan.ElementsUnreadable).Append('.');
    }
}
