using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     The classifier positions selected on the «Коды» tab — the working set the later tabs
///     («Позиции», «Выбор», «Предпросмотр») operate on. Positions are built by the caller: the
///     «Коды» tab publishes the checked codes with their titles here; the «Позиции» tab publishes
///     its edited descriptions back through the explicit «Применить набор».
/// </summary>
public sealed class WorkingSetService
{
    private IReadOnlyList<ClassifierPosition> _positions = Array.Empty<ClassifierPosition>();

    /// <summary>
    ///     The current working-set positions, in the order the codes were selected. The element
    ///     selection tab reads this list as the AI source of codes and descriptions.
    /// </summary>
    public IReadOnlyList<ClassifierPosition> Positions => _positions;

    /// <summary>
    ///     Raised on the UI thread after the working set has been replaced. The argument is whether
    ///     the replacement starts the position set from scratch: the «Коды» tab's «Применить
    ///     набор» does (the previous descriptions are dropped), the «Позиции» tab's apply does not
    ///     (it publishes exactly the rows shown).
    /// </summary>
    public event Action<bool>? Changed;

    /// <summary>
    ///     Replaces the working set with the given positions. This is the explicit «Применить
    ///     набор» action of the «Коды» and «Позиции» tabs: the AI pipeline reads the applied
    ///     descriptions, so partly edited rows never reach it.
    /// </summary>
    /// <param name="resetRows">
    ///     Whether the position set starts from scratch; the «Позиции» tab drops its preserved
    ///     rows and shows exactly the new positions.
    /// </param>
    public void SetPositions(IReadOnlyList<ClassifierPosition> positions, bool resetRows = false)
    {
        if (positions is null) throw new ArgumentNullException(nameof(positions));

        _positions = positions.ToList();
        Changed?.Invoke(resetRows);
    }
}
