using System.Collections.Generic;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Сборка результата позиции-периметра по измерению Revit-слоя: по внешнему контуру плиты построена
///     стена, её суммарная длина — периметр. Общая часть методов «по плите перекрытия над цоколем»
///     (<see cref="PlinthPerimeterBySlabWallMethod" />) и «по плите 1-го этажа»
///     (<see cref="PlinthPerimeterByPlinthSlabMethod" />): различаются только выбранная плита и тексты.
/// </summary>
internal static class PlinthPerimeterMeasureResult
{
    /// <summary>Результат по измерению: значение — суммарная длина построенных стен.</summary>
    /// <param name="context">Контекст расчёта (настройки, снимок, титулы документов).</param>
    /// <param name="measure">Измерение периметра Revit-слоя.</param>
    /// <param name="plateRuleValue">Строка проверочного следа «какая плита взята в расчёт».</param>
    /// <param name="ruleNote">Пояснение правила под таблицей «Правило».</param>
    /// <param name="formulaNote">Пояснение способа под таблицей «Формула».</param>
    public static TepMethodResult Create(
        TepCalculationContext context,
        TepPlinthPerimeterMeasure measure,
        string plateRuleValue,
        string ruleNote,
        string? formulaNote)
    {
        string corpus = string.IsNullOrWhiteSpace(measure.Corpus) ? "корпус не задан" : "корпус «" + measure.Corpus!.Trim() + "»";
        var rule = new TepTraceSection(
            "Правило",
            new[] { "Правило", "Значение" },
            new[]
            {
                new[] { "Плита", plateRuleValue },
                new[]
                {
                    "Найдено",
                    context.GetDocumentTitle(measure.DocumentKey) + ", Id " + ElementIdsText(measure.ElementIds)
                    + ", площадь " + TepValueText.Number(measure.AreaSquareMeters) + " "
                    + TepUnitText.Short(TepUnit.SquareMeter) + " (" + corpus + ")"
                },
                new[] { "Уровень стены", measure.LevelName ?? "—" },
                new[] { "Стена по контуру плиты", "толщина 1 мм, высота — высота этажа (расстояние до следующего уровня)" },
                new[] { "Построено стен", measure.CreatedElementIds.Count.ToString() },
                new[] { "Источник периметра", measure.Source }
            },
            ruleNote);
        var formula = new TepTraceSection(
            "Формула",
            new[] { "Правило", "Значение" },
            new[]
            {
                new[] { "Периметр", TepValueText.Number(measure.PerimeterMeters) + " " + TepUnitText.Short(TepUnit.Meter) },
                new[] { "Способ", "суммарная длина стен по внешнему контуру плиты" }
            },
            formulaNote);
        TepTrace trace = TepTrace.FromSections(rule, formula);

        int floor = measure.FloorNumber;
        if (!string.IsNullOrWhiteSpace(measure.Note))
        {
            return TepMethodResult.Warning(measure.PerimeterMeters, measure.Note!, trace)
                .WithDemonstrableFloors(new[] { floor });
        }

        return TepMethodResult.Calculated(measure.PerimeterMeters, trace).WithDemonstrableFloors(new[] { floor });
    }

    /// <summary>Id плит измерения строкой: у объединённой плиты этажа — через «+».</summary>
    public static string ElementIdsText(IReadOnlyList<long> elementIds) =>
        elementIds.Count == 0 ? "—" : string.Join("+", elementIds);
}
