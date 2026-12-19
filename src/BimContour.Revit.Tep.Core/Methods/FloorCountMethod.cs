using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Подсчёт количества надземных или подземных этажей по уникальным значениям параметра этажа
///     у элементов активного документа и загруженных связей.
/// </summary>
public sealed class FloorCountMethod : ITepPositionMethod
{
    private readonly bool _aboveGround;

    /// <summary>
    ///     Создаёт метод подсчёта этажей.
    /// </summary>
    /// <param name="aboveGround">Считать надземные этажи (номера больше нуля) или подземные (меньше нуля).</param>
    public FloorCountMethod(bool aboveGround)
    {
        _aboveGround = aboveGround;
    }

    /// <inheritdoc />
    public string Id => _aboveGround ? TepPositionCatalog.MethodIds.FloorCountAbove : TepPositionCatalog.MethodIds.FloorCountUnderground;

    /// <inheritdoc />
    public string PositionId => _aboveGround ? "floor-count-above" : "floor-count-underground";

    /// <inheritdoc />
    public string DisplayName => _aboveGround ? "Уникальные номера надземных этажей" : "Уникальные номера подземных этажей";

    /// <inheritdoc />
    public string Description => "Считаются уникальные значения параметра этажа у элементов активного документа и загруженных связей.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        List<int> floors = context.Floors.ElementFloorNumbers
            .Where(number => _aboveGround ? number > 0 : number < 0)
            .OrderBy(number => number)
            .ToList();

        string parameter = context.Settings.FloorParameterName;
        if (floors.Count == 0)
        {
            return TepMethodResult.NoData(
                _aboveGround
                    ? "В модели нет элементов с номерами надземных этажей в параметре «" + parameter + "»."
                    : "В модели нет элементов с номерами подземных этажей в параметре «" + parameter + "».",
                TepTrace.FromSections(BuildFloorsTrace(context)));
        }

        int totalElements = context.Snapshot.Elements.Count(e => e.FloorNumber is int number && (_aboveGround ? number > 0 : number < 0));
        TepTrace trace = TepTrace.FromSections(
            BuildFloorsTrace(context),
            new TepTraceSection(
                "Источник значений",
                new[] { "Параметр", "Учитываются", "Документы" },
                new[]
                {
                    new[]
                    {
                        parameter,
                        _aboveGround ? "номера этажей > 0" : "номера этажей < 0",
                        context.GetDocumentsSummary(context.Snapshot.Documents.Select(d => d.Key))
                    }
                },
                "Этажей: " + floors.Count + ", элементов с этажом: " + totalElements + "."));

        return TepMethodResult.Calculated(floors.Count, trace);
    }

    private TepTraceSection BuildFloorsTrace(TepCalculationContext context)
    {
        var rows = new List<string[]>();
        List<int> floors = context.Floors.ElementFloorNumbers.Where(n => _aboveGround ? n > 0 : n < 0).OrderBy(n => n).ToList();
        foreach (int floorNumber in floors)
        {
            List<TepElementRecord> elements = context.Snapshot.Elements
                .Where(e => e.FloorNumber == floorNumber)
                .ToList();
            TepFloor? floor = context.Floors.Find(floorNumber);
            rows.Add(new[]
            {
                FloorNumberParser.Format(floorNumber),
                floor?.ElevationMeters is double elevation ? TepValueText.Elevation(elevation) : "—",
                elements.Select(e => context.GetDocumentTitle(e.DocumentKey)).Distinct(StringComparer.Ordinal).Count().ToString(),
                elements.Count.ToString()
            });
        }

        return new TepTraceSection(
            _aboveGround ? "Надземные этажи" : "Подземные этажи",
            new[] { "Этаж", "Отметка уровня", "Документов", "Элементов" },
            rows,
            floors.Count == 0 ? "Этажи с заполненным параметром не найдены." : "Каждая строка — этаж, встретившийся у элементов модели.");
    }
}
