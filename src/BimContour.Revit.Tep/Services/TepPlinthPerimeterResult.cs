using System;
using System.Collections.Generic;
using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Результат построения стены по периметру плиты КР 1-го этажа: измерение периметра (если построить
///     удалось), пояснения и ошибка.
/// </summary>
public sealed class TepPlinthPerimeterResult
{
    /// <summary>Создаёт результат.</summary>
    /// <param name="measure">Измерение периметра; <see langword="null" />, если построить не удалось.</param>
    /// <param name="messages">Пояснения: сколько стен создано/переиспользовано, что заменено.</param>
    /// <param name="error">Ошибка, если периметр получить нельзя.</param>
    public TepPlinthPerimeterResult(
        TepPlinthPerimeterMeasure? measure = null,
        IReadOnlyList<string>? messages = null,
        string? error = null)
    {
        Measure = measure;
        Messages = messages ?? Array.Empty<string>();
        Error = error;
    }

    /// <summary>Создаёт результат с пояснениями и ошибкой (измерения нет).</summary>
    /// <param name="messages">Пояснения: что и почему не построено.</param>
    /// <param name="error">Ошибка, если периметр получить нельзя.</param>
    public TepPlinthPerimeterResult(IReadOnlyList<string> messages, string? error)
        : this(null, messages, error)
    {
    }

    /// <summary>Измерение периметра НЧ; <see langword="null" />, если построить не удалось.</summary>
    public TepPlinthPerimeterMeasure? Measure { get; }

    /// <summary>Пояснения: сколько стен создано/переиспользовано, что заменено.</summary>
    public IReadOnlyList<string> Messages { get; }

    /// <summary>Ошибка, если периметр получить нельзя.</summary>
    public string? Error { get; }

    /// <summary>Измерение получено.</summary>
    public bool HasMeasurement => Measure is not null && Measure.HasValue;

    /// <summary>Есть ошибка.</summary>
    public bool HasError => !string.IsNullOrEmpty(Error);
}
