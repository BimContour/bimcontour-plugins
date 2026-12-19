using System;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Failure-препроцессор проверочной геометрии: предупреждения Revit удаляются, а разрешаемые ошибки
///     (прежде всего ошибки объединения стен «Не удалось сохранить элементы присоединенными»)
///     разрешаются стандартным вариантом Revit (для ошибок объединения — отсоединение элементов),
///     поэтому транзакция фиксируется, а проверочные элементы остаются в модели.
/// </summary>
/// <remarks>
///     <para>
///         Предупреждения удаляются, а не разрешаются удалением созданных элементов: при подавленных
///         диалогах и при внешнем failure-скоупе расчёта (<c>TepCalculationRunner</c>) предупреждение,
///         например «Элементы имеют повторяющиеся значения «Марка»», приводит к откату транзакции —
///         <c>Transaction.Commit()</c> возвращает <c>TransactionStatus.RolledBack</c> без исключения,
///         и построенной геометрии в документе не остаётся, а кнопка «Показать контур в модели» не
///         находит элементов.
///     </para>
///     <para>
///         Ошибки объединения появляются у проверочных стен толщиной 1 мм: они ложатся по контуру
///         плиты КР и при попытке объединиться друг с другом или с существующими стенами модели Revit
///         не может сохранить часть соединений. У таких ошибок есть варианты разрешения (отсоединить
///         элементы): разрешение средствами Revit оставляет сами элементы в модели и позволяет
///         транзакции зафиксироваться. Ошибки без вариантов разрешения, а также повреждение документа
///         не подменяются: транзакция откатывается, и вызывающий код сообщает статус. Регистрируется
///         на транзакции через <c>FailureHandlingOptions.SetFailuresPreprocessor</c>.
///     </para>
/// </remarks>
internal sealed class TepWarningSuppressor : IFailuresPreprocessor
{
    /// <inheritdoc />
    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        foreach (FailureMessageAccessor message in failuresAccessor.GetFailureMessages())
        {
            FailureSeverity severity = message.GetSeverity();
            if (severity == FailureSeverity.Warning)
            {
                failuresAccessor.DeleteWarning(message);
                continue;
            }

            // Только ошибки: повреждение документа (FailureSeverity.DocumentCorruption) и ошибки без
            // вариантов разрешения не трогаем — иначе скрыли бы реальную проблему модели.
            if (severity != FailureSeverity.Error || !message.HasResolutions()) continue;

            try
            {
                // У ошибок объединения проверочных стен (основной случай) вариант разрешения Revit —
                // отсоединить элементы; сами элементы при этом остаются в модели и попадают в измерение.
                failuresAccessor.ResolveFailure(message);
            }
            catch (Exception)
            {
                // Revit не принял разрешение — исходная ошибка важнее: транзакция откатится (RolledBack),
                // и вызывающий код покажет статус.
            }
        }

        return FailureProcessingResult.Continue;
    }
}
