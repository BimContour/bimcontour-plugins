using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Количество машиномест на заданном этаже: элементы категории «Парковка» с нужным значением
///     параметра этажа. Отсутствие элементов на этаже — это значение 0, а не отсутствие данных.
///     Позиция считает только подземные этажи −1/−2/−3: элементы надземной парковки — отдельная
///     статья каталога (по документации), в плагин не входят, но показываются в проверочном следе
///     в разделе «Не входят в позиции», чтобы «все парковки модели» не читались как машиноместа позиции.
/// </summary>
public sealed class ParkingCountMethod : ITepPositionMethod
{
    /// <summary>Первый подземный этаж, который считает каталог.</summary>
    private const int FirstUndergroundFloorNumber = -1;

    /// <summary>Последний подземный этаж, который считает каталог.</summary>
    private const int LastUndergroundFloorNumber = -3;

    private readonly int _floorNumber;

    /// <summary>
    ///     Создаёт метод подсчёта машиномест.
    /// </summary>
    /// <param name="floorNumber">Номер этажа (отрицательный для подземной парковки).</param>
    public ParkingCountMethod(int floorNumber)
    {
        _floorNumber = floorNumber;
    }

    /// <inheritdoc />
    public string Id
    {
        get
        {
            switch (_floorNumber)
            {
                case -1: return TepPositionCatalog.MethodIds.ParkingFloorMinus1;
                case -2: return TepPositionCatalog.MethodIds.ParkingFloorMinus2;
                default: return TepPositionCatalog.MethodIds.ParkingFloorMinus3;
            }
        }
    }

    /// <inheritdoc />
    public string PositionId => "parking-minus" + Math.Abs(_floorNumber);

    /// <inheritdoc />
    public string DisplayName => "Элементы категории «Парковка» по этажу";

    /// <inheritdoc />
    public string Description =>
        "Считаются экземпляры категории машиномест с номером этажа -1, -2 или -3; экземпляр категории — одно машиноместо. "
        + "Надземные машиноместа — отдельная статья по документации и в позиции 15–17 не входят.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        string categoryName = context.Settings.ParkingCategoryName;
        List<TepElementRecord> allParking = context.Snapshot.Elements
            .Where(e => e.Kind == TepElementKind.Parking)
            .ToList();
        List<TepElementRecord> onFloor = allParking
            .Where(e => e.FloorNumber == _floorNumber)
            .ToList();

        if (allParking.Count == 0)
        {
            return TepMethodResult.NoData(
                "В активном документе и загруженных связях не найдено элементов категории «" + categoryName
                + "». Проверьте имя категории в настройках плагина и состав модели.",
                TepTrace.FromSections(BuildParkingByFloorTrace(context, allParking)));
        }

        TepTraceSection source = new(
            "Элементы на этаже",
            new[] { "Этаж", "Элементов", "Документы" },
            new[]
            {
                new[]
                {
                    FloorNumberParser.Format(_floorNumber),
                    onFloor.Count.ToString(),
                    context.GetDocumentsSummary(onFloor.Select(e => e.DocumentKey))
                }
            },
            onFloor.Count == 0
                ? "На этаже " + FloorNumberParser.Format(_floorNumber) + " машиномест нет — значение 0."
                : "Считаются экземпляры категории «" + categoryName
                  + "» с этим номером этажа; один экземпляр — одно машиноместо.");

        TepTraceSection byFloor = BuildParkingByFloorTrace(context, allParking);
        TepTraceSection notCounted = BuildNotCountedTrace(context, allParking);
        TepMethodResult result = TepMethodResult.Calculated(
            onFloor.Count,
            TepTrace.FromSections(source, byFloor, notCounted));
        return result;
    }

    /// <summary>
    ///     Сводка по всем этажам модели (сверка): одна строка на этаж. В позиции 15–17 входят только
    ///     этажи −1/−2/−3, остальные показывает раздел «Не входят в позиции».
    /// </summary>
    private static TepTraceSection BuildParkingByFloorTrace(TepCalculationContext context, IReadOnlyList<TepElementRecord> allParking)
    {
        var rows = allParking
            .Where(e => e.FloorNumber is not null)
            .GroupBy(e => e.FloorNumber!.Value)
            .OrderBy(group => group.Key)
            .Select(group => new[]
            {
                FloorNumberParser.Format(group.Key) + (IsCatalogFloor(group.Key) ? string.Empty : " (не входит в позиции)"),
                group.Count().ToString(),
                context.GetDocumentsSummary(group.Select(e => e.DocumentKey))
            })
            .ToList();
        return new TepTraceSection(
            "Все элементы категории «" + context.Settings.ParkingCategoryName + "» по этажам (сверка)",
            new[] { "Этаж", "Элементов", "Документы" },
            rows,
            rows.Count == 0
                ? "У элементов категории не заполнен параметр этажа."
                : "Показаны все этажи модели. Позиции 15–17 считают только подземные этажи −1/−2/−3; "
                  + "элементы других этажей в них не входят.");
    }

    /// <summary>
    ///     Раздел «Не входят в позиции»: надземные этажи, этажи вне каталога и элементы без номера
    ///     этажа. Это делает явным, почему сводка «все элементы категории» больше значения позиции, —
    ///     чтобы сводка не читалась как «машиноместа = все парковки».
    /// </summary>
    private TepTraceSection BuildNotCountedTrace(TepCalculationContext context, IReadOnlyList<TepElementRecord> allParking)
    {
        var rows = new List<string[]>();
        List<TepElementRecord> notCounted = allParking
            .Where(e => e.FloorNumber is int floor && !IsCatalogFloor(floor))
            .ToList();
        foreach (var group in notCounted.GroupBy(e => e.FloorNumber!.Value).OrderBy(group => group.Key))
        {
            string reason = group.Key > 0
                ? "надземная парковка — отдельная статья по документации, в каталог не входит"
                : group.Key == 0
                    ? "этаж 0 вне каталога позиций"
                    : "этаж ниже -3 — таких позиций в каталоге нет";
            rows.Add(new[]
            {
                FloorNumberParser.Format(group.Key),
                group.Count().ToString(),
                context.GetDocumentsSummary(group.Select(e => e.DocumentKey)),
                reason
            });
        }

        List<TepElementRecord> withoutFloor = allParking.Where(e => e.FloorNumber is null).ToList();
        if (withoutFloor.Count > 0)
        {
            rows.Add(new[]
            {
                "—",
                withoutFloor.Count.ToString(),
                context.GetDocumentsSummary(withoutFloor.Select(e => e.DocumentKey)),
                "номер этажа не задан — в позиции не входит; заполните «" + context.Settings.FloorParameterName + "»"
            });
        }

        return new TepTraceSection(
            "Не входят в позиции",
            new[] { "Этаж", "Элементов", "Документы", "Причина" },
            rows,
            "Всего элементов категории «" + context.Settings.ParkingCategoryName + "»: " + allParking.Count
            + "; из них на этаже " + FloorNumberParser.Format(_floorNumber) + ": " + allParking.Count(e => e.FloorNumber == _floorNumber)
            + "; не входят в позиции: " + (notCounted.Count + withoutFloor.Count) + ".");
    }

    private static bool IsCatalogFloor(int floorNumber) =>
        floorNumber <= FirstUndergroundFloorNumber && floorNumber >= LastUndergroundFloorNumber;
}
