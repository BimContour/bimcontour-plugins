using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Результат сбора данных модели: готовый снимок для Core-расчёта и предупреждения сборки
///     (незагруженные или непрочитанные связи, непрочитанные элементы и уровни).
/// </summary>
public sealed class TepCalculationInput
{
    /// <summary>
    ///     Создаёт входные данные расчёта.
    /// </summary>
    /// <param name="snapshot">Снимок модели.</param>
    /// <param name="warnings">Предупреждения сборки на русском языке.</param>
    public TepCalculationInput(TepModelSnapshot snapshot, IReadOnlyList<string> warnings)
    {
        Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        Warnings = warnings ?? throw new ArgumentNullException(nameof(warnings));
    }

    /// <summary>Снимок модели: документы, уровни и элементы.</summary>
    public TepModelSnapshot Snapshot { get; }

    /// <summary>Предупреждения сборки снимка; расчёт учитывает их в отчёте.</summary>
    public IReadOnlyList<string> Warnings { get; }
}
