using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Высота типового этажа — самая частая высота среди надземных этажей, начиная с заданного этажа
///     (по умолчанию со 2-го). При равенстве частот выбирается меньшая высота.
/// </summary>
public sealed class TypicalFloorHeightMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.TypicalFloorHeight;

    /// <inheritdoc />
    public string PositionId => "typical-floor-height";

    /// <inheritdoc />
    public string DisplayName => "Самая частая высота надземных этажей";

    /// <inheritdoc />
    public string Description => "Высоты этажей считаются по перекрытиям КР; типовой — самое частое значение.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        int firstFloor = context.Settings.TypicalFloorFirstFloor;
        var heights = new List<(int Floor, double Height)>();
        foreach (TepFloor floor in context.Floors.Floors)
        {
            if (!floor.IsAboveGround || floor.Number < firstFloor) continue;
            double? height = TepFloorHeights.Resolve(context, floor.Number).HeightMeters;
            if (height is not null) heights.Add((floor.Number, height.Value));
        }

        if (heights.Count == 0)
        {
            return TepMethodResult.NoData(
                "Не найдено высот надземных этажей начиная с " + firstFloor + "-го: в модели нет перекрытий КР и уровней с отметками для этих этажей.",
                TepTrace.FromSections(BuildKnownFloorsTrace(context)));
        }

        var groups = heights
            .GroupBy(item => Math.Round(item.Height, 2))
            .Select(group => new
            {
                Height = group.Key,
                Floors = group.Select(item => item.Floor).OrderBy(number => number).ToList()
            })
            .OrderByDescending(group => group.Floors.Count)
            .ThenBy(group => group.Height)
            .ToList();

        var winner = groups[0];
        var rows = heights
            .OrderBy(item => item.Floor)
            .Select(item => new[]
            {
                FloorNumberParser.Format(item.Floor),
                TepValueText.Number(item.Height),
                Math.Abs(Math.Round(item.Height, 2) - winner.Height) < 0.005 ? "типовой" : string.Empty
            })
            .ToList();
        var frequencyRows = groups
            .Select(group => new[]
            {
                TepValueText.Number(group.Height),
                group.Floors.Count.ToString(),
                string.Join(", ", group.Floors.Select(FloorNumberParser.Format))
            })
            .ToList();

        TepTrace trace = TepTrace.FromSections(
            new TepTraceSection(
                "Высоты надземных этажей",
                new[] { "Этаж", "Высота, м", "Типовой" },
                rows,
                "Учитываются надземные этажи с номерами от " + firstFloor + " и выше."),
            new TepTraceSection(
                "Частота высот",
                new[] { "Высота, м", "Этажей", "Этажи" },
                frequencyRows,
                "Выбрана высота " + TepValueText.Number(winner.Height) + " м — встретилась у " + winner.Floors.Count + " этаж(ей)."),
            new TepTraceSection(
                "Правило",
                new[] { "Первое значение", "Условие" },
                new[] { new[] { TepValueText.Number(winner.Height) + " м", "максимальная частота; при равенстве — меньшая высота" } },
                null));

        return TepMethodResult.Calculated(winner.Height, trace);
    }

    private static TepTraceSection BuildKnownFloorsTrace(TepCalculationContext context)
    {
        var rows = context.Floors.Floors
            .Where(f => f.IsAboveGround && f.ElevationMeters is not null)
            .Select(f => new[]
            {
                FloorNumberParser.Format(f.Number),
                f.LevelName ?? "—",
                TepValueText.Elevation(f.ElevationMeters!.Value)
            })
            .ToList();
        return new TepTraceSection(
            "Надземные этажи с отметками",
            new[] { "Этаж", "Уровень", "Отметка" },
            rows,
            rows.Count == 0 ? "В модели не найдено надземных этажей с уровнями." : null);
    }
}
