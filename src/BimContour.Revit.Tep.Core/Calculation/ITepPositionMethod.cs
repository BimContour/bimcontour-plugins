namespace BimContour.Revit.Tep.Core.Calculation;

/// <summary>
///     Способ расчёта одной позиции ТЭП. У позиции может быть несколько методов (разные правила);
///     активный метод выбирается в настройках плагина.
/// </summary>
public interface ITepPositionMethod
{
    /// <summary>Идентификатор метода (латиница, kebab-case).</summary>
    string Id { get; }

    /// <summary>Идентификатор позиции, которую считает метод.</summary>
    string PositionId { get; }

    /// <summary>Название метода для интерфейса.</summary>
    string DisplayName { get; }

    /// <summary>Короткое описание правила расчёта для проверяющего.</summary>
    string Description { get; }

    /// <summary>
    ///     Выполняет расчёт и возвращает значение, статус и проверочный след.
    /// </summary>
    TepMethodResult Calculate(TepCalculationContext context);
}
