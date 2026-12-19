using System.Collections.Generic;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Периметр ПЧ по плите КР уровня ПЧ: по внешнему контуру плиты перекрытия КР (код классификатора
///     08.01.07) уровня ПЧ плагин строит в модели тонкую стену высотой подземного этажа, а значение
///     позиции — суммарная длина этой стены. Revit-стена повторяет контур плиты точно (включая дуги),
///     поэтому её длина и есть периметр ПЧ — тот же способ, что и у периметра НЧ (позиция 6).
/// </summary>
/// <remarks>
///     Измерение выполняет Revit-слой и кладёт его в снимок модели
///     (<see cref="TepModelSnapshot.UndergroundPerimeter" />); если плиты уровня ПЧ нет или стену
///     построить нельзя, метод возвращается к прежнему контурному расчёту ГНС со статусом
///     «Предупреждение».
/// </remarks>
public sealed class UndergroundPerimeterBySlabWallMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.UndergroundPerimeterSlabWall;

    /// <inheritdoc />
    public string PositionId => "perimeter-underground";

    /// <inheritdoc />
    public string DisplayName => "Длина стены по внешнему контуру плиты КР уровня ПЧ";

    /// <inheritdoc />
    public string Description =>
        "По внешнему контуру плиты КР уровня ПЧ (код 08.01.07) строится стена толщиной 1 мм и высотой подземного этажа (расстояние до следующего уровня); периметр — суммарная длина этой стены.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        TepPlinthPerimeterMeasure? measure = context.Snapshot.UndergroundPerimeter;
        if (measure is not null && measure.HasValue) return CalculateByMeasure(context, measure);

        // Плита КР уровня ПЧ не найдена или стена по её контуру не построена (например, документ
        // открыт только для чтения) — оставляем прежний контурный расчёт ГНС, но со статусом
        // «Предупреждение»: проверяющий должен видеть, что периметр взят не по плите.
        TepMethodResult fallback = TepContourSupport.CalculateUndergroundContourPerimeter(context);
        const string fallbackNote =
            "Плита КР уровня ПЧ не найдена или стена по её контуру не построена — периметр взят по контуру ГНС (альтернативный расчёт).";
        if (fallback.Value is double fallbackValue)
        {
            string note = fallback.Note is null ? fallbackNote : fallback.Note + " " + fallbackNote;
            return TepMethodResult.Warning(fallbackValue, note, fallback.Trace)
                .WithDemonstrableFloors(fallback.DemonstrableFloors);
        }

        string noDataNote = fallback.Note is null ? fallbackNote : fallback.Note + " " + fallbackNote;
        return TepMethodResult.NoData(noDataNote, fallback.Trace);
    }

    /// <summary>
    ///     Результат по измерению Revit-слоя: плита уровня ПЧ, построенная по её контуру стена и
    ///     суммарная длина.
    /// </summary>
    private static TepMethodResult CalculateByMeasure(TepCalculationContext context, TepPlinthPerimeterMeasure measure)
    {
        string slabCode = context.Settings.FloorSlabTypeCode;
        string corpus = string.IsNullOrWhiteSpace(measure.Corpus) ? "корпус не задан" : "корпус «" + measure.Corpus!.Trim() + "»";
        var rule = new TepTraceSection(
            "Правило",
            new[] { "Правило", "Значение" },
            new[]
            {
                new[] { "Плита КР уровня ПЧ", "тип с кодом «" + slabCode + "» в уровне ПЧ (" + FloorNumberText(measure.FloorNumber) + ")" },
                new[]
                {
                    "Плита",
                    context.GetDocumentTitle(measure.DocumentKey) + ", Id " + ElementIdsText(measure.ElementIds)
                    + ", площадь " + TepValueText.Number(measure.AreaSquareMeters) + " "
                    + TepUnitText.Short(TepUnit.SquareMeter) + " (" + corpus + ")"
                },
                new[] { "Уровень стены", measure.LevelName ?? "—" },
                new[] { "Стена по контуру плиты", "толщина 1 мм, высота — высота подземного этажа (расстояние до следующего уровня)" },
                new[] { "Построено стен", measure.CreatedElementIds.Count.ToString() },
                new[] { "Источник периметра", measure.Source }
            },
            "По внешнему контуру плиты КР уровня ПЧ строится стена высотой этажа; периметр ПЧ = её суммарная длина.");
        var formula = new TepTraceSection(
            "Формула",
            new[] { "Правило", "Значение" },
            new[]
            {
                new[] { "Периметр ПЧ", TepValueText.Number(measure.PerimeterMeters) + " " + TepUnitText.Short(TepUnit.Meter) },
                new[] { "Способ", "суммарная длина стены по внешнему контуру плиты КР уровня ПЧ" }
            },
            null);
        TepTrace trace = TepTrace.FromSections(rule, formula);

        int demonstrableFloor = measure.FloorNumber;
        if (!string.IsNullOrWhiteSpace(measure.Note))
        {
            return TepMethodResult.Warning(measure.PerimeterMeters, measure.Note!, trace)
                .WithDemonstrableFloors(new[] { demonstrableFloor });
        }

        return TepMethodResult.Calculated(measure.PerimeterMeters, trace).WithDemonstrableFloors(new[] { demonstrableFloor });
    }

    /// <summary>Номер этажа измерения строкой пользователя («-1 этаж»).</summary>
    private static string FloorNumberText(int floorNumber) =>
        FloorNumberParser.Format(floorNumber) + " этаж";

    /// <summary>Id плит измерения строкой: у объединённой плиты этажа — через «+».</summary>
    private static string ElementIdsText(IReadOnlyList<long> elementIds) =>
        elementIds.Count == 0 ? "—" : string.Join("+", elementIds);
}
