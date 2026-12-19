using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Полный результат прогона ТЭП: отчёт Core-расчёта по всей модели, снимок, по которому он
///     посчитан, предупреждения сборки, итог сверки с моделью и время выполнения.
/// </summary>
public sealed class TepCalculationResult
{
    /// <summary>
    ///     Создаёт результат прогона.
    /// </summary>
    /// <param name="report">Отчёт расчёта по позициям.</param>
    /// <param name="snapshot">Снимок модели, по которому считался отчёт.</param>
    /// <param name="warnings">Предупреждения сборки снимка.</param>
    /// <param name="duration">Сколько занял сбор данных и расчёт.</param>
    /// <param name="corpora">Корпуса, найденные в снимке (справочно; на расчёт больше не влияют).</param>
    /// <param name="corpusElementCounts">
    ///     Число элементов по каждому корпусу (справочно).
    /// </param>
    /// <param name="validationSummary">
    ///     Итог сверки данных с моделью после основных методов («Сверка с моделью: …») или пустая строка.
    /// </param>
    public TepCalculationResult(
        TepReport report,
        TepModelSnapshot snapshot,
        IReadOnlyList<string> warnings,
        TimeSpan duration,
        IReadOnlyList<string>? corpora = null,
        IReadOnlyDictionary<string, int>? corpusElementCounts = null,
        string? validationSummary = null)
    {
        Report = report ?? throw new ArgumentNullException(nameof(report));
        Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        Warnings = warnings ?? throw new ArgumentNullException(nameof(warnings));
        Duration = duration;
        Corpora = corpora ?? snapshot.Corpora;
        CorpusElementCounts = corpusElementCounts ?? snapshot.CorpusElementCounts;
        ValidationSummary = validationSummary ?? string.Empty;
    }

    /// <summary>Отчёт расчёта по позициям каталога для одного корпуса.</summary>
    public TepReport Report { get; }

    /// <summary>Снимок модели, по которому считался отчёт.</summary>
    public TepModelSnapshot Snapshot { get; }

    /// <summary>Предупреждения сборки снимка.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Длительность прогона.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Корпуса, найденные в снимке; для каждого считается свой ТЭП.</summary>
    public IReadOnlyList<string> Corpora { get; }

    /// <summary>Число элементов снимка по каждому корпусу — для подписи в списке выбора корпуса.</summary>
    public IReadOnlyDictionary<string, int> CorpusElementCounts { get; }

    /// <summary>
    ///     Итог сверки данных с моделью после основных методов («Сверка с моделью: …»); пустая строка —
    ///     сверка не выполнялась.
    /// </summary>
    public string ValidationSummary { get; }

    /// <summary>Корпус, к которому относится отчёт (больше не заполняется — расчёт по всей модели).</summary>
    public string? Corpus => Report.Corpus;
}
