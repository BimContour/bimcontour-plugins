using BimContour.Revit.StubCode.Core.Planning;
using BimContour.Revit.StubCode.Core.Results;
using BimContour.Revit.StubCode.Core.Settings;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.StubCode.Services;

/// <summary>
///     The run orchestrator of the module: <see cref="Find" /> scans the document and builds the write
///     plan for the preview table, <see cref="Apply" /> repeats the same scan and plan and writes the
///     stub code, then builds the results table model. The caller guarantees the Revit thread and a
///     valid API context — the engine itself only sequences the scanner, the planner and the writer.
/// </summary>
public sealed class StubCodeEngine
{
    private readonly IStubCodeScanner _scanner;
    private readonly IStubCodeWriter _writer;
    private readonly ILogger<StubCodeEngine> _logger;

    public StubCodeEngine(
        IStubCodeScanner scanner,
        IStubCodeWriter writer,
        ILogger<StubCodeEngine> logger)
    {
        _scanner = scanner ?? throw new ArgumentNullException(nameof(scanner));
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Scans the document and plans the writes without changing the model — the «Проверить» pass.
    /// </summary>
    public StubCodePlan Find(
        Document document,
        StubCodeOptions options,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var scan = _scanner.Scan(document, options.ParameterName, progress);
        var plan = StubCodePlanner.Plan(scan, options.StubCode, options.OverwriteExisting);

        LogPlan(plan);
        return plan;
    }

    /// <summary>
    ///     Scans the document, plans the writes and writes the stub code in one transaction — the
    ///     «Записать код» pass. The result rows report the actual per-type outcomes, so the table never
    ///     promises a write that Revit rolled back.
    /// </summary>
    public StubRunResult Apply(
        Document document,
        StubCodeOptions options,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var plan = Find(document, options, progress);
        var outcomes = _writer.Write(document, plan, options.ParameterName, progress);
        var result = StubCodeResultBuilder.Build(plan, outcomes);

        LogRun(options, result);
        return result;
    }

    /// <summary>
    ///     Logs the plan: how many elements were scanned and judged «empty», how the planned writes
    ///     split over the actions. The per-action counters come from the plan rows, so a log entry
    ///     stays as detailed as the plan itself.
    /// </summary>
    private void LogPlan(StubCodePlan plan)
    {
        _logger.LogInformation(
            "StubCode: проверка завершена — элементов {Elements}, невидимых в 3D {Empty}, типов {Types} (из них записать {WriteTypes}, перезаписать {OverwriteTypes}), без изменений {Unchanged}, сохранить существующий {KeepExisting}, только чтение {ReadOnly}, без типа {WithoutType}, без параметра {WithoutParameter}, не прочитано {Unreadable}.",
            plan.Scan.ElementsScanned,
            plan.Elements,
            plan.Types,
            plan.WriteTypes,
            plan.OverwriteTypes,
            plan.UnchangedElements,
            plan.KeepExistingElements,
            plan.ReadOnlyElements,
            plan.Scan.ElementsWithoutType,
            plan.Scan.ElementsWithoutParameter,
            plan.Scan.ElementsUnreadable);
    }

    /// <summary>
    ///     Logs the write result from the built summary: the type-level and the element-level counters,
    ///     plus a warning when part of the model did not receive the code.
    /// </summary>
    private void LogRun(StubCodeOptions options, StubRunResult result)
    {
        var summary = result.Summary;

        _logger.LogInformation(
            "StubCode: запись кода «{StubCode}» в параметр «{ParameterName}» завершена — элементов {Elements}, типов {Types}, записано типов {WrittenTypes}, перезаписано {OverwrittenTypes}, ошибок типов {FailedTypes}; элементов: записано {WrittenElements}, перезаписано {OverwrittenElements}, без изменений {UnchangedElements}, сохранён существующий {KeepExistingElements}, только чтение {ReadOnlyElements}, без параметра {MissingParameterElements}, ошибок {FailedElements}.",
            options.StubCode,
            options.ParameterName,
            summary.Elements,
            summary.Types,
            summary.WrittenTypes,
            summary.OverwrittenTypes,
            summary.FailedTypes,
            summary.WrittenElements,
            summary.OverwrittenElements,
            summary.UnchangedElements,
            summary.KeepExistingElements,
            summary.ReadOnlyElements,
            summary.MissingParameterElements,
            summary.FailedElements);

        if (!summary.HasProblems) return;

        _logger.LogWarning(
            "StubCode: часть элементов не получила код — без типа {WithoutType}, без параметра {WithoutParameter}, не прочитано {Unreadable}, только чтение {ReadOnly}, ошибок {Failed}.",
            summary.ElementsWithoutType,
            summary.ElementsWithoutParameter,
            summary.ElementsUnreadable,
            summary.ReadOnlyElements,
            summary.FailedElements);
    }
}
