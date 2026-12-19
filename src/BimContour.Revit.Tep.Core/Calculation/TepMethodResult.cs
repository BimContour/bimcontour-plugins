using System;
using System.Collections.Generic;

namespace BimContour.Revit.Tep.Core.Calculation;

/// <summary>
///     Результат выполнения одного метода расчёта: значение в единицах позиции, статус и проверочный след.
/// </summary>
public sealed class TepMethodResult
{
    private TepMethodResult(
        double? value,
        TepResultStatus status,
        TepTrace trace,
        string? note,
        IReadOnlyList<int>? demonstrableFloors = null)
    {
        Value = value;
        Status = status;
        Trace = trace;
        Note = note;
        DemonstrableFloors = demonstrableFloors ?? Array.Empty<int>();
    }

    /// <summary>Значение в единицах позиции; <see langword="null" />, если не посчитано.</summary>
    public double? Value { get; }

    /// <summary>Статус расчёта.</summary>
    public TepResultStatus Status { get; }

    /// <summary>Проверочный след: шаги, объясняющие значение.</summary>
    public TepTrace Trace { get; }

    /// <summary>Короткое примечание (причина отсутствия данных, предупреждение).</summary>
    public string? Note { get; }

    /// <summary>
    ///     Этажи, по контурам которых можно создать проверочное перекрытие в модели (для подтверждения
    ///     проверяющему). Пусто — позиция не геометрическая или контуров нет.
    /// </summary>
    public IReadOnlyList<int> DemonstrableFloors { get; }

    /// <summary>Возвращает копию результата с указанными этажами для проверки в модели.</summary>
    public TepMethodResult WithDemonstrableFloors(IReadOnlyList<int>? floors) =>
        new(Value, Status, Trace, Note, floors);

    /// <summary>Значение получено.</summary>
    public static TepMethodResult Calculated(double value, TepTrace? trace = null, string? note = null) =>
        new(value, TepResultStatus.Calculated, trace ?? TepTrace.Empty, note);

    /// <summary>Значение получено с предупреждением.</summary>
    public static TepMethodResult Warning(double value, string message, TepTrace? trace = null) =>
        new(value, TepResultStatus.Warning, trace ?? TepTrace.Empty, message);

    /// <summary>Данных для расчёта недостаточно.</summary>
    public static TepMethodResult NoData(string message, TepTrace? trace = null) =>
        new(null, TepResultStatus.NoData, trace ?? TepTrace.Empty, message);

    /// <summary>Метод ещё не реализован.</summary>
    public static TepMethodResult NotImplemented(string message, TepTrace? trace = null) =>
        new(null, TepResultStatus.NotImplemented, trace ?? TepTrace.Empty, message);

    /// <summary>Данных для расчёта недостаточно (проверочный шаг передан отдельной секцией).</summary>
    public static TepMethodResult NoData(string message, TepTraceSection section) =>
        new(null, TepResultStatus.NoData, TepTrace.FromSections(section), message);

    /// <summary>Значение получено с предупреждением (проверочный шаг передан отдельной секцией).</summary>
    public static TepMethodResult Warning(double value, string message, TepTraceSection section) =>
        new(value, TepResultStatus.Warning, TepTrace.FromSections(section), message);

    /// <summary>Ошибка расчёта.</summary>
    public static TepMethodResult Error(string message, TepTrace? trace = null) =>
        new(null, TepResultStatus.Error, trace ?? TepTrace.Empty, message);
}
