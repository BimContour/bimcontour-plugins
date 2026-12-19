using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Floors;

/// <summary>
///     Результат определения высоты этажа: значение, источник (перекрытия КР, уровни Revit или геометрия)
///     и шаг проверки.
/// </summary>
public sealed class TepFloorHeight
{
    /// <summary>Создаёт результат.</summary>
    public TepFloorHeight(int floorNumber, double? heightMeters, string source, string? note, TepTrace trace)
    {
        FloorNumber = floorNumber;
        HeightMeters = heightMeters;
        Source = source;
        Note = note;
        Trace = trace;
    }

    /// <summary>Номер этажа.</summary>
    public int FloorNumber { get; }

    /// <summary>Высота этажа, м; <see langword="null" />, если определить не удалось.</summary>
    public double? HeightMeters { get; }

    /// <summary>Источник высоты: «перекрытия КР», «уровни» или «геометрия».</summary>
    public string Source { get; }

    /// <summary>Примечание (например, почему высота взята не по перекрытиям КР).</summary>
    public string? Note { get; }

    /// <summary>Проверочный след с исходными отметками перекрытий или уровней.</summary>
    public TepTrace Trace { get; }
}

/// <summary>
///     Определение высоты этажа. Основная методика — по перекрытиям КР: высота этажа N = низ перекрытия
///     этажа N+1 − верх перекрытия этажа N − 0,150 м (для -1 этажа вышележащий — 1-й). Если перекрытий КР
///     нет или у них не прочитаны отметки, высота берётся по разнице отметок уровней Revit, а для верхнего
///     этажа — по верхней отметке конструкций. Общая логика для методов высот, площадей поверхности и объёмов.
/// </summary>
public static class TepFloorHeights
{
    /// <summary>
    ///     Величина 0,150 м, вычитаемая из разницы отметок перекрытий по методике:
    ///     высота этажа = низ перекрытия следующего этажа − верх перекрытия этого этажа − 0,150 м.
    /// </summary>
    public const double HeightDeductionMeters = 0.15;

    /// <summary>Источник высоты: плиты перекрытий КР.</summary>
    public const string SlabSource = "перекрытия КР";

    /// <summary>Источник высоты: разница отметок уровней Revit.</summary>
    public const string LevelSource = "уровни";

    /// <summary>Источник высоты: верхняя отметка конструкций верхнего этажа.</summary>
    public const string GeometrySource = "геометрия";

    /// <summary>
    ///     Определяет высоту этажа.
    /// </summary>
    /// <param name="context">Контекст расчёта.</param>
    /// <param name="floorNumber">Номер этажа.</param>
    public static TepFloorHeight Resolve(TepCalculationContext context, int floorNumber)
    {
        TepFloor? floor = context.Floors.Find(floorNumber);
        if (floor is null)
        {
            return new TepFloorHeight(
                floorNumber, null, "нет этажа",
                "Этаж не найден — высоту определить нельзя.",
                TepTrace.Single(
                    "Отметки уровней",
                    new[] { "Этаж", "Уровень", "Отметка" },
                    Array.Empty<string[]>(),
                    "Нет этажа с номером " + FloorNumberParser.Format(floorNumber) + "."));
        }

        string slabCode = (context.Settings.FloorSlabTypeCode ?? string.Empty).Trim();
        int nextFloorNumber = floorNumber == -1 ? 1 : floorNumber + 1;
        TepElementRecord? currentSlab = FindSlab(context, floorNumber);
        TepElementRecord? nextSlab = FindSlab(context, nextFloorNumber);

        if (currentSlab?.MaxZMeters is double currentTop && nextSlab?.MinZMeters is double nextBottom)
        {
            double height = nextBottom - currentTop - HeightDeductionMeters;
            return new TepFloorHeight(
                floorNumber, height, SlabSource, null,
                BuildSlabTrace(context, floorNumber, nextFloorNumber, slabCode, currentSlab, nextSlab, currentTop, nextBottom, height));
        }

        if (floor.ElevationMeters is double current)
        {
            double? next = context.Floors.GetNextElevation(floorNumber);
            if (next is not null)
            {
                TepFloor? nextFloor = context.Floors.Find(nextFloorNumber);
                double height = next.Value - current;
                string? fallback = BuildSlabFallbackNote(
                    context, floorNumber, nextFloorNumber, slabCode, currentSlab, nextSlab, "разнице отметок уровней");
                TepTrace trace = TepTrace.FromSections(
                    new TepTraceSection(
                        "Отметки уровней",
                        new[] { "Этаж", "Уровень", "Отметка" },
                        new[]
                        {
                            new[] { FloorNumberParser.Format(floorNumber), floor.LevelName ?? "—", TepValueText.Elevation(current) },
                            new[] { FloorNumberParser.Format(nextFloorNumber), nextFloor?.LevelName ?? "—", TepValueText.Elevation(next.Value) }
                        },
                        "Высота = отметка вышележащего уровня − отметка этажа = " + TepValueText.Number(height) + " м."
                        + (fallback is null ? string.Empty : " " + fallback)),
                    BuildSourceTrace(context, floor, nextFloor));
                return new TepFloorHeight(floorNumber, height, LevelSource, fallback, trace);
            }

            // Верхний этаж: вышележащего уровня нет — верхняя граница по геометрии конструкций этажа.
            List<double> tops = context.Snapshot.Elements
                .Where(element => element.FloorNumber == floorNumber)
                .Where(element => element.Kind == TepElementKind.Roof || element.Kind == TepElementKind.Floor
                                  || element.Kind == TepElementKind.Beam || element.Kind == TepElementKind.Column
                                  || element.Kind == TepElementKind.Wall)
                .Select(element => element.MaxZMeters)
                .Where(z => z is not null)
                .Select(z => z!.Value)
                .ToList();

            string? slabFallback = BuildSlabFallbackNote(
                context, floorNumber, nextFloorNumber, slabCode, currentSlab, nextSlab, "верхней отметке конструкций этажа");

            if (tops.Count == 0)
            {
                return new TepFloorHeight(
                    floorNumber, null, "нет вышележащего уровня и геометрии",
                    "Для верхнего этажа нет вышележащего уровня и нет геометрии конструкций, по которой можно взять верхнюю отметку."
                    + (slabFallback is null ? string.Empty : " " + slabFallback),
                    TepTrace.Single(
                        "Отметки уровней",
                        new[] { "Этаж", "Уровень", "Отметка" },
                        new[] { new[] { FloorNumberParser.Format(floorNumber), floor.LevelName ?? "—", TepValueText.Elevation(current) } },
                        "Нет ни вышележащего уровня, ни геометрии конструкций этажа."));
            }

            double top = tops.Max();
            double geometricHeight = top - current;
            return new TepFloorHeight(
                floorNumber, geometricHeight, GeometrySource,
                "Вышележащего уровня нет: верхняя граница взята по верхней отметке конструкций этажа."
                + (slabFallback is null ? string.Empty : " " + slabFallback),
                TepTrace.FromSections(
                    new TepTraceSection(
                        "Верхняя граница по геометрии",
                        new[] { "Этаж", "Уровень", "Отметка низа", "Верх конструкций", "Высота" },
                        new[]
                        {
                            new[]
                            {
                                FloorNumberParser.Format(floorNumber), floor.LevelName ?? "—",
                                TepValueText.Elevation(current), TepValueText.Elevation(top), TepValueText.Number(geometricHeight)
                            }
                        },
                        "Вышележащего уровня нет: высота = верх конструкций этажа − отметка уровня этажа."
                        + (slabFallback is null ? string.Empty : " " + slabFallback)),
                    BuildSourceTrace(context, floor, null)));
        }

        return new TepFloorHeight(
            floorNumber, null, "нет отметки",
            "У этажа " + FloorNumberParser.Format(floorNumber) + " нет отметки уровня, а перекрытия КР не дали высоту: "
            + DescribeMissingSlabPair(floorNumber, nextFloorNumber, slabCode, currentSlab, nextSlab),
            TepTrace.Single(
                "Отметки уровней",
                new[] { "Этаж", "Уровень", "Отметка" },
                Array.Empty<string[]>(),
                "Нет отметки уровня и нет пары перекрытий КР с прочитанными отметками верха/низа."));
    }

    /// <summary>
    ///     Наибольшая по площади плита перекрытия этажа с заданным кодом классификатора: если на этаже
    ///     несколько перекрытий, берётся главная плита этажа, а мелкие (приямки, террасы, козырьки) — нет.
    /// </summary>
    /// <remarks>
    ///     На самом нижнем подземном этаже плитой основания служит фундаментная плита
    ///     (<see cref="Settings.TepSettings.FoundationSlabTypeCode" />): она может лежать в категории
    ///     «Перекрытия», поэтому ищется по коду типа, а не только по виду «Фундамент несущей конструкции».
    ///     Без этого мелкая плита КР, вынесенная наверх (уровень нижний, а верх — как у вышележащего
    ///     этажа), давала отрицательную высоту этажа.
    /// </remarks>
    private static TepElementRecord? FindSlab(TepCalculationContext context, int floorNumber)
    {
        string floorSlabCode = (context.Settings.FloorSlabTypeCode ?? string.Empty).Trim();
        TepElementRecord? floorSlab = FindLargestPlate(context, floorNumber, floorSlabCode, allowFoundationKind: false);
        string foundationCode = (context.Settings.FoundationSlabTypeCode ?? string.Empty).Trim();
        if (foundationCode.Length == 0 || !IsLowestUndergroundFloor(context, floorNumber)) return floorSlab;

        TepElementRecord? foundation = FindLargestPlate(context, floorNumber, foundationCode, allowFoundationKind: true);
        if (foundation is null) return floorSlab;
        return (foundation.AreaSquareMeters ?? 0.0) > (floorSlab?.AreaSquareMeters ?? 0.0) ? foundation : floorSlab;
    }

    /// <summary>Наибольшая по площади плита этажа с заданным кодом типа (перекрытия и/или фундаментные плиты).</summary>
    private static TepElementRecord? FindLargestPlate(
        TepCalculationContext context,
        int floorNumber,
        string typeCode,
        bool allowFoundationKind)
    {
        if (typeCode.Length == 0) return null;

        TepElementRecord? best = null;
        double bestArea = double.NegativeInfinity;
        foreach (TepElementRecord element in context.Snapshot.Elements)
        {
            if (element.Kind != TepElementKind.Floor
                && !(allowFoundationKind && element.Kind == TepElementKind.FoundationSlab)) continue;
            if (!BelongsToFloor(element, floorNumber)) continue;
            if (!string.Equals((element.TypeCode ?? string.Empty).Trim(), typeCode, StringComparison.OrdinalIgnoreCase)) continue;

            double area = element.AreaSquareMeters ?? 0.0;
            if (best is null || area > bestArea)
            {
                best = element;
                bestArea = area;
            }
        }

        return best;
    }

    /// <summary>
    ///     Этаж относится к плитам: параметр номера этажа или имя уровня (как в выборе плиты этажа
    ///     <see cref="Geometry.TepSlabPlateSelector" />) — плита ПЧ может стоять на уровне с другим
    ///     номером в параметре.
    /// </summary>
    private static bool BelongsToFloor(TepElementRecord element, int floorNumber)
    {
        if (element.FloorNumber == floorNumber) return true;
        return FloorNumberParser.ParseLevelName(element.LevelName) == floorNumber;
    }

    /// <summary>Самый нижний подземный этаж среди этажей элементов снимка.</summary>
    private static bool IsLowestUndergroundFloor(TepCalculationContext context, int floorNumber)
    {
        if (floorNumber >= 0) return false;

        int? lowest = null;
        foreach (int number in context.Floors.ElementFloorNumbers)
        {
            if (number >= 0) continue;
            if (lowest is null || number < lowest.Value) lowest = number;
        }

        return lowest == floorNumber;
    }

    /// <summary>
    ///     Шаг проверки для высоты по перекрытиям КР: обе плиты с отметками верха/низа и формула.
    /// </summary>
    private static TepTrace BuildSlabTrace(
        TepCalculationContext context,
        int floorNumber,
        int nextFloorNumber,
        string slabCode,
        TepElementRecord currentSlab,
        TepElementRecord nextSlab,
        double top,
        double bottom,
        double height)
    {
        var rows = new List<string[]>
        {
            new[]
            {
                FloorNumberParser.Format(floorNumber),
                context.GetDocumentTitle(currentSlab.DocumentKey),
                currentSlab.LevelName ?? "—",
                AreaText(currentSlab.AreaSquareMeters),
                TepValueText.Elevation(top),
                ElevationText(currentSlab.MinZMeters)
            },
            new[]
            {
                FloorNumberParser.Format(nextFloorNumber),
                context.GetDocumentTitle(nextSlab.DocumentKey),
                nextSlab.LevelName ?? "—",
                AreaText(nextSlab.AreaSquareMeters),
                ElevationText(nextSlab.MaxZMeters),
                TepValueText.Elevation(bottom)
            }
        };

        return TepTrace.FromSections(
            new TepTraceSection(
                "Перекрытия КР по этажам",
                new[] { "Этаж", "Документ", "Уровень", "Площадь, м²", "Верх, м", "Низ, м" },
                rows,
                "Плиты отбираются по коду «" + slabCode + "»; если на этаже несколько плит — берётся наибольшая по площади."
                + " На нижнем подземном этаже плитой основания служит фундаментная плита (код «"
                + (context.Settings.FoundationSlabTypeCode ?? string.Empty) + "»)."),
            new TepTraceSection(
                "Формула",
                new[] { "Правило", "Значение" },
                new[]
                {
                    new[]
                    {
                        "Высота этажа",
                        "низ перекрытия этажа " + FloorNumberParser.Format(nextFloorNumber) + " − верх перекрытия этажа "
                        + FloorNumberParser.Format(floorNumber) + " − 0,150 м"
                    },
                    new[] { "Низ перекрытия этажа " + FloorNumberParser.Format(nextFloorNumber), TepValueText.Elevation(bottom) },
                    new[] { "Верх перекрытия этажа " + FloorNumberParser.Format(floorNumber), TepValueText.Elevation(top) },
                    new[] { "Вычитается", "0,150 м" },
                    new[] { "Высота этажа", TepValueText.Number(height) + " м" }
                }));
    }

    /// <summary>
    ///     Примечание о том, почему высоту не удалось взять по перекрытиям КР: <see langword="null" />,
    ///     если перекрытие следующего этажа отсутствует вместе с самим вышележащим этажом (верхний этаж).
    /// </summary>
    private static string? BuildSlabFallbackNote(
        TepCalculationContext context,
        int floorNumber,
        int nextFloorNumber,
        string slabCode,
        TepElementRecord? currentSlab,
        TepElementRecord? nextSlab,
        string source)
    {
        string? reason;
        if (currentSlab is null && nextSlab is null)
        {
            reason = slabCode.Length == 0
                ? "Код перекрытия КР не задан"
                : "Перекрытия КР с кодом «" + slabCode + "» не найдены";
        }
        else if (nextSlab is null)
        {
            reason = context.Floors.Find(nextFloorNumber) is null
                ? null
                : "Не найдено перекрытие КР этажа " + FloorNumberParser.Format(nextFloorNumber) + " (код «" + slabCode + "»)";
        }
        else if (currentSlab is null)
        {
            reason = "Не найдено перекрытие КР этажа " + FloorNumberParser.Format(floorNumber) + " (код «" + slabCode + "»)";
        }
        else
        {
            reason = "Не прочитаны отметки верха/низа перекрытий КР";
        }

        return reason is null ? null : reason + " — высота по " + source + ".";
    }

    /// <summary>Короткое описание отсутствующих перекрытий КР для случая, когда отметки уровня тоже нет.</summary>
    private static string DescribeMissingSlabPair(
        int floorNumber,
        int nextFloorNumber,
        string slabCode,
        TepElementRecord? currentSlab,
        TepElementRecord? nextSlab)
    {
        if (currentSlab is null || nextSlab is null)
        {
            string code = slabCode.Length == 0 ? "не задан" : "код «" + slabCode + "»";
            return "нет перекрытия КР этого этажа или этажа " + FloorNumberParser.Format(nextFloorNumber)
                   + " (" + code + ").";
        }

        return "у перекрытий КР не прочитаны отметки верха/низа.";
    }

    /// <summary>
    ///     Строка проверки «документ → этаж → уровень → элементов с этажом»: показывает, откуда взята
    ///     отметка уровня.
    /// </summary>
    private static TepTraceSection BuildSourceTrace(TepCalculationContext context, TepFloor floor, TepFloor? nextFloor)
    {
        var rows = new List<string[]>
        {
            new[]
            {
                floor.DocumentKey is null ? "—" : context.GetDocumentTitle(floor.DocumentKey),
                FloorNumberParser.Format(floor.Number),
                floor.LevelName ?? "—",
                context.Snapshot.Elements.Count(element => element.FloorNumber == floor.Number).ToString()
            }
        };
        if (nextFloor is not null)
        {
            rows.Add(new[]
            {
                nextFloor.DocumentKey is null ? "—" : context.GetDocumentTitle(nextFloor.DocumentKey),
                FloorNumberParser.Format(nextFloor.Number),
                nextFloor.LevelName ?? "—",
                context.Snapshot.Elements.Count(element => element.FloorNumber == nextFloor.Number).ToString()
            });
        }

        return new TepTraceSection(
            "Источник отметок",
            new[] { "Документ", "Этаж", "Уровень", "Элементов с этажом" },
            rows,
            "Отметки взяты из уровней Revit.");
    }

    private static string ElevationText(double? value) => value is double elevation ? TepValueText.Elevation(elevation) : "—";

    private static string AreaText(double? value) =>
        value is double area ? area.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) : "—";
}
