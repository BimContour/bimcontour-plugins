using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Calculation;

/// <summary>
///     Результат расчёта одной позиции: значение, статус, метод и проверочный след.
/// </summary>
public sealed class TepPositionResult
{
    /// <summary>
    ///     Создаёт результат позиции.
    /// </summary>
    /// <param name="position">Описание позиции.</param>
    /// <param name="methodId">Идентификатор применённого метода.</param>
    /// <param name="methodDisplayName">Название применённого метода.</param>
    /// <param name="result">Результат метода.</param>
    public TepPositionResult(TepPosition position, string methodId, string methodDisplayName, TepMethodResult result)
    {
        Position = position;
        MethodId = methodId;
        MethodDisplayName = methodDisplayName;
        Result = result;
    }

    /// <summary>Описание позиции.</summary>
    public TepPosition Position { get; }

    /// <summary>Идентификатор применённого метода.</summary>
    public string MethodId { get; }

    /// <summary>Название применённого метода.</summary>
    public string MethodDisplayName { get; }

    /// <summary>Результат метода.</summary>
    public TepMethodResult Result { get; }

    /// <summary>Значение в единицах позиции, готовое к показу.</summary>
    public string ValueText => Result.Status == TepResultStatus.Calculated || Result.Status == TepResultStatus.Warning
        ? TepValueText.Format(Result.Value, Position.Unit)
        : "—";

    /// <summary>Подпись статуса.</summary>
    public string StatusText => TepResultStatusText.Get(Result.Status);
}

/// <summary>
///     Итоговый отчёт прогона: документы, результаты по всем позициям, предупреждения.
/// </summary>
public sealed class TepReport
{
    /// <summary>
    ///     Создаёт отчёт.
    /// </summary>
    public TepReport(
        IReadOnlyList<TepDocumentInfo> documents,
        IReadOnlyList<TepPositionResult> positions,
        IReadOnlyList<string> warnings,
        DateTime calculatedAt,
        IReadOnlyList<TepFloorContour>? floorContours = null,
        string? corpus = null)
    {
        Documents = documents;
        Positions = positions;
        Warnings = warnings;
        CalculatedAt = calculatedAt;
        FloorContours = floorContours ?? Array.Empty<TepFloorContour>();
        Corpus = corpus;
    }

    /// <summary>Документы прогона (первый — активный).</summary>
    public IReadOnlyList<TepDocumentInfo> Documents { get; }

    /// <summary>Результаты по позициям в порядке каталога.</summary>
    public IReadOnlyList<TepPositionResult> Positions { get; }

    /// <summary>Предупреждения сборки модели.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Время расчёта.</summary>
    public DateTime CalculatedAt { get; }

    /// <summary>Контуры этажей, по которым можно создать проверочное перекрытие в модели.</summary>
    public IReadOnlyList<TepFloorContour> FloorContours { get; }

    /// <summary>
    ///     Корпус, по которому посчитан отчёт; <see langword="null" /> — расчёт по всей модели (без
    ///     разделения по корпусам). У каждого корпуса свои ТЭП, поэтому в окне отчёт всегда относится
    ///     к одному корпусу.
    /// </summary>
    public string? Corpus { get; }

    /// <summary>Находит контур этажа для проверки расчёта в модели.</summary>
    public TepFloorContour? FindFloorContour(int floorNumber)
    {
        foreach (TepFloorContour contour in FloorContours)
        {
            if (contour.FloorNumber == floorNumber) return contour;
        }

        return null;
    }

    /// <summary>Документы, из которых собраны данные, одной строкой.</summary>
    public string DocumentsSummary => Documents.Count == 0
        ? "нет документов"
        : string.Join("; ", Documents.Select(d => d.IsLinked ? "связь: " + d.Title : "активный: " + d.Title));

    /// <summary>Сколько позиций посчитано.</summary>
    public int CalculatedCount => Positions.Count(p => p.Result.Status == TepResultStatus.Calculated || p.Result.Status == TepResultStatus.Warning);

    /// <summary>Сколько позиций без значения.</summary>
    public int NotCalculatedCount => Positions.Count - CalculatedCount;

    /// <summary>Находит результат позиции по её идентификатору.</summary>
    public TepPositionResult? Find(string positionId)
    {
        foreach (TepPositionResult result in Positions)
        {
            if (string.Equals(result.Position.Id, positionId, StringComparison.Ordinal)) return result;
        }

        return null;
    }

    /// <summary>
    ///     Текст отчёта для буфера обмена: шапка, документы, таблица позиций.
    /// </summary>
    public string BuildClipboardText()
    {
        var builder = new StringBuilder();
        builder.AppendLine("ТЭП (технико-экономические показатели)");
        if (!string.IsNullOrEmpty(Corpus)) builder.AppendLine("Корпус: " + Corpus);
        builder.AppendLine("Документы: " + DocumentsSummary);
        builder.AppendLine();
        builder.AppendLine("№\tНаименование\tЕд.\tЗначение\tСтатус\tМетод");
        foreach (TepPositionResult result in Positions)
        {
            builder.Append(result.Position.Order).Append('\t')
                .Append(result.Position.Title).Append('\t')
                .Append(TepUnitText.Short(result.Position.Unit)).Append('\t')
                .Append(result.ValueText).Append('\t')
                .Append(result.StatusText).Append('\t')
                .AppendLine(result.MethodDisplayName);
        }

        if (Warnings.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("Предупреждения:");
            foreach (string warning in Warnings) builder.AppendLine("— " + warning);
        }

        return builder.ToString();
    }
}

/// <summary>
///     Выполняет расчёт всех позиций каталога по снимку модели.
/// </summary>
public sealed class TepCalculator
{
    private readonly TepMethodRegistry _registry;

    /// <summary>Создаёт калькулятор с реестром методов.</summary>
    public TepCalculator(TepMethodRegistry registry)
    {
        _registry = registry;
    }

    /// <summary>Создаёт калькулятор с методами MVP.</summary>
    public TepCalculator()
        : this(TepMethodRegistry.CreateDefault())
    {
    }

    /// <summary>
    ///     Считает все позиции каталога. Исключения методов не прерывают прогон: позиция получает статус «Ошибка».
    /// </summary>
    /// <param name="snapshot">Снимок модели.</param>
    /// <param name="settings">Настройки расчёта.</param>
    /// <param name="warnings">Предупреждения сборки снимка.</param>
    /// <param name="corpus">
    ///     Не используется: корпус больше не влияет на расчёт — все позиции считаются по всей модели
    ///     (активный документ и загруженные связи). Параметр оставлен для совместимости вызовов.
    /// </param>
    public TepReport Calculate(
        TepModelSnapshot snapshot,
        Settings.TepSettings settings,
        IReadOnlyList<string>? warnings = null,
        string? corpus = null)
    {
        _ = corpus;
        IReadOnlyList<string> actualWarnings = warnings ?? new List<string>();
        var context = new TepCalculationContext(snapshot, settings, actualWarnings);
        var results = new List<TepPositionResult>();

        foreach (TepPosition position in TepPositionCatalog.All)
        {
            string methodId = settings.GetSelectedMethod(position.Id) ?? position.DefaultMethodId;
            if (!position.MethodIds.Contains(methodId, StringComparer.Ordinal))
            {
                methodId = position.DefaultMethodId;
            }

            ITepPositionMethod? method = _registry.Find(position.Id, methodId);
            TepMethodResult result;
            if (method is null)
            {
                result = TepMethodResult.NotImplemented(
                    "Метод расчёта «" + methodId + "» ещё не реализован. Позиция заявлена в каталоге, но значение не считается.");
                results.Add(new TepPositionResult(position, methodId, "не реализован", result));
                continue;
            }

            try
            {
                result = method.Calculate(context);
            }
            catch (Exception exception)
            {
                result = TepMethodResult.Error("Ошибка расчёта: " + exception.Message);
            }

            results.Add(new TepPositionResult(position, method.Id, method.DisplayName, result));
        }

        var demonstrableFloors = new SortedSet<int>();
        foreach (TepPositionResult position in results)
        {
            foreach (int floorNumber in position.Result.DemonstrableFloors) demonstrableFloors.Add(floorNumber);
        }

        var contours = new List<TepFloorContour>(demonstrableFloors.Count);
        foreach (int floorNumber in demonstrableFloors)
        {
            TepFloorContour contour = context.Geometry.GetContour(floorNumber);
            if (contour.HasValue) contours.Add(contour);
        }

        return new TepReport(snapshot.Documents, results, actualWarnings, DateTime.Now, contours, corpus: null);
    }
}
