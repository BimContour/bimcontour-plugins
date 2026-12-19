using System;
using System.Collections.Generic;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Результат построения стен по плитам КР надземных этажей: измерения периметров (по этажам),
///     пояснения и ошибка.
/// </summary>
public sealed class TepSlabPerimeterResult
{
    /// <summary>Создаёт результат.</summary>
    /// <param name="measures">Измерения периметров по этажам; пусто, если построить не удалось.</param>
    /// <param name="messages">Пояснения: сколько этажей создано/переиспользовано, что заменено.</param>
    /// <param name="error">Ошибка, если периметры получить нельзя.</param>
    public TepSlabPerimeterResult(
        IReadOnlyList<Core.Model.TepPlinthPerimeterMeasure>? measures = null,
        IReadOnlyList<string>? messages = null,
        string? error = null)
    {
        Measures = measures ?? Array.Empty<Core.Model.TepPlinthPerimeterMeasure>();
        Messages = messages ?? Array.Empty<string>();
        Error = error;
    }

    /// <summary>Создаёт результат с пояснениями и ошибкой (измерений нет).</summary>
    /// <param name="messages">Пояснения: что и почему не построено.</param>
    /// <param name="error">Ошибка, если периметры получить нельзя.</param>
    public TepSlabPerimeterResult(IReadOnlyList<string> messages, string? error)
        : this(null, messages, error)
    {
    }

    /// <summary>Измерения периметров по этажам, по возрастанию номера этажа.</summary>
    public IReadOnlyList<Core.Model.TepPlinthPerimeterMeasure> Measures { get; }

    /// <summary>Пояснения: сколько этажей создано/переиспользовано, что заменено.</summary>
    public IReadOnlyList<string> Messages { get; }

    /// <summary>Ошибка, если периметры получить нельзя.</summary>
    public string? Error { get; }

    /// <summary>Хотя бы один периметр измерен.</summary>
    public bool HasMeasurements => Measures.Count > 0;

    /// <summary>Есть ошибка.</summary>
    public bool HasError => !string.IsNullOrEmpty(Error);
}
