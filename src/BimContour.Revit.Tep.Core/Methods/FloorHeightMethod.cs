using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Высота этажа по методике: из разницы отметок перекрытий КР — низ перекрытия вышележащего этажа
///     минус верх перекрытия этого этажа минус 0,150 м (этаж N и N+1; для -1 этажа вышележащий уровень — 1-й
///     этаж, +0,000). Если перекрытий КР нет или у них не прочитаны отметки, высота берётся по разнице
///     отметок уровней, а для верхнего этажа — по верхней отметке конструкций этого этажа.
/// </summary>
public sealed class FloorHeightMethod : ITepPositionMethod
{
    private readonly int _floorNumber;

    /// <summary>
    ///     Создаёт метод для указанного этажа.
    /// </summary>
    /// <param name="floorNumber">Номер этажа (может быть отрицательным).</param>
    public FloorHeightMethod(int floorNumber)
    {
        _floorNumber = floorNumber;
    }

    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.FloorHeight;

    /// <inheritdoc />
    public string PositionId => "floor-height-" + (_floorNumber < 0 ? "minus" + System.Math.Abs(_floorNumber) : _floorNumber.ToString());

    /// <inheritdoc />
    public string DisplayName => "Разница отметок перекрытий КР";

    /// <inheritdoc />
    public string Description => "Высота этажа = низ перекрытия КР вышележащего этажа − верх перекрытия КР этого этажа − 0,150 м; без перекрытий — по отметкам уровней.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        TepFloor? floor = context.Floors.Find(_floorNumber);
        if (floor is null)
        {
            return TepMethodResult.NoData(
                "Этаж " + FloorNumberParser.Format(_floorNumber) + " не найден: в модели нет уровня с таким номером этажа и элементов с этим номером в параметре этажа.",
                TepTrace.FromSections(BuildKnownFloorsTrace(context)));
        }

        TepFloorHeight height = TepFloorHeights.Resolve(context, _floorNumber);
        if (height.HeightMeters is double value)
        {
            return TepMethodResult.Calculated(value, height.Trace, height.Note);
        }

        return TepMethodResult.NoData(height.Note ?? "Высоту этажа определить не удалось.", height.Trace);
    }

    private static TepTraceSection BuildKnownFloorsTrace(TepCalculationContext context)
    {
        var rows = context.Floors.Floors
            .Where(f => f.ElevationMeters is not null)
            .Select(f => new[]
            {
                FloorNumberParser.Format(f.Number),
                f.LevelName ?? "—",
                TepValueText.Elevation(f.ElevationMeters!.Value)
            })
            .ToList();
        return new TepTraceSection(
            "Этажи модели с отметками",
            new[] { "Этаж", "Уровень", "Отметка" },
            rows,
            rows.Count == 0 ? "В модели не найдено уровней с номерами этажей — проверьте имена уровней и параметр этажа." : "Доступные этажи и их уровни.");
    }
}
