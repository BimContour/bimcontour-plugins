using System;
using System.Collections.Generic;
using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Результат построения проверочных элементов-объёмов по плитам КР этажей: измерения по этажам,
///     пояснения и ошибка.
/// </summary>
public sealed class TepFloorVolumeResult
{
    /// <summary>Создаёт результат.</summary>
    /// <param name="measures">Измерения объёмов по этажам; пусто, если построить не удалось.</param>
    /// <param name="messages">Пояснения: сколько этажей создано/переиспользовано, что заменено.</param>
    /// <param name="error">Ошибка, если объёмы получить нельзя.</param>
    public TepFloorVolumeResult(
        IReadOnlyList<TepFloorVolumeMeasure>? measures = null,
        IReadOnlyList<string>? messages = null,
        string? error = null)
    {
        Measures = measures ?? Array.Empty<TepFloorVolumeMeasure>();
        Messages = messages ?? Array.Empty<string>();
        Error = error;
    }

    /// <summary>Создаёт результат с пояснениями и ошибкой (измерений нет).</summary>
    /// <param name="messages">Пояснения: что и почему не построено.</param>
    /// <param name="error">Ошибка, если объёмы получить нельзя.</param>
    public TepFloorVolumeResult(IReadOnlyList<string> messages, string? error)
        : this(null, messages, error)
    {
    }

    /// <summary>Измерения объёмов по этажам, по возрастанию номера этажа.</summary>
    public IReadOnlyList<TepFloorVolumeMeasure> Measures { get; }

    /// <summary>Пояснения: сколько этажей создано/переиспользовано, что заменено.</summary>
    public IReadOnlyList<string> Messages { get; }

    /// <summary>Ошибка, если объёмы получить нельзя.</summary>
    public string? Error { get; }

    /// <summary>Хотя бы один объём измерен.</summary>
    public bool HasMeasurements => Measures.Count > 0;

    /// <summary>Есть ошибка.</summary>
    public bool HasError => !string.IsNullOrEmpty(Error);
}
