using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>Общие фильтры элементов для позиций, считающихся по частям здания.</summary>
internal static class TepElementFilters
{
    /// <summary>Элемент надземной части: параметр ПЧ = 0 либо (без него) номер этажа больше нуля.</summary>
    public static bool IsAboveGround(TepElementRecord element) =>
        element.Underground == false || (element.Underground is null && (element.FloorNumber ?? 0) > 0);

    /// <summary>Элемент подземной части: параметр ПЧ = 1 либо (без него) номер этажа меньше нуля.</summary>
    public static bool IsUnderground(TepElementRecord element) =>
        element.Underground == true || (element.Underground is null && (element.FloorNumber ?? 0) < 0);

    /// <summary>Код классификатора типа начинается с префикса (например, «08.» — ж/б конструкции).</summary>
    public static bool HasCodePrefix(string? typeCode, string prefix)
    {
        if (string.IsNullOrWhiteSpace(typeCode) || string.IsNullOrWhiteSpace(prefix)) return false;
        return typeCode!.Trim().StartsWith(prefix.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Код классификатора типа совпадает с заданным (для фундаментной плиты 08.01.01).</summary>
    public static bool HasCode(string? typeCode, string code)
    {
        if (string.IsNullOrWhiteSpace(typeCode) || string.IsNullOrWhiteSpace(code)) return false;
        return string.Equals(typeCode!.Trim(), code.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
///     Высота надземной части: от ч.п. 1-го этажа (+0,000) до максимальной верхней отметки ж/б конструкций
///     надземной части (по префиксу кода классификатора, по умолчанию «08.»). Если ж/б элементов нет,
///     верхняя граница берётся по перекрытиям/кровле с предупреждением (в АР-модели без КЖ-связи).
/// </summary>
public sealed class AboveGroundPartHeightMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.HeightAboveGroundPart;

    /// <inheritdoc />
    public string PositionId => "height-above-ground-part";

    /// <inheritdoc />
    public string DisplayName => "max верх ж/б конструкций НЧ − 0,000";

    /// <inheritdoc />
    public string Description => "Максимальная верхняя отметка ж/б элементов надземной части минус отметка 1-го этажа.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        (double baseline, string baselineText) = ResolveBaseline(context);
        string prefix = context.Settings.ConcreteTypeCodePrefix;
        List<TepElementRecord> concrete = context.Snapshot.Elements
            .Where(TepElementFilters.IsAboveGround)
            .Where(element => element.MaxZMeters is not null)
            .Where(element => TepElementFilters.HasCodePrefix(element.TypeCode, prefix))
            .ToList();

        TepTraceSection rule = new(
            "Правило",
            new[] { "Правило", "Значение" },
            new[]
            {
                new[] { "Отметка +0,000", baselineText },
                new[] { "Ж/б элементы", "код типа начинается с «" + prefix + "»" },
                new[] { "Учитывается", "надземная часть (Demo_Подземная часть = 0)" },
                new[] { "Верхняя отметка", "максимальная верхняя отметка (MaxZ) ж/б элементов" }
            },
            "Высота = верхняя отметка монолита − отметка 1-го этажа.");

        if (concrete.Count == 0)
        {
            List<TepElementRecord> fallback = context.Snapshot.Elements
                .Where(TepElementFilters.IsAboveGround)
                .Where(element => element.MaxZMeters is not null)
                .Where(element => element.Kind == TepElementKind.Roof || element.Kind == TepElementKind.Floor
                                  || element.Kind == TepElementKind.Beam || element.Kind == TepElementKind.Column
                                  || element.Kind == TepElementKind.Wall)
                .ToList();
            if (fallback.Count == 0)
            {
                return TepMethodResult.NoData(
                    "Ж/б конструкций (код «" + prefix + "») и перекрытий/кровли надземной части в снимке нет — "
                    + "подключите КЖ-модель и проверьте код классификатора типов.", rule);
            }

            double fallbackTop = fallback.Max(element => element.MaxZMeters!.Value);
            double fallbackHeight = fallbackTop - baseline;
            TepTrace fallbackTrace = TepTrace.FromSections(
                rule,
                BuildExtremeSection(context, fallback, element => element.MaxZMeters!.Value, descending: true),
                new TepTraceSection(
                    "Формула",
                    new[] { "Правило", "Значение" },
                    new[]
                    {
                        new[] { "Верх конструкций", TepValueText.Elevation(fallbackTop) },
                        new[] { "Высота", TepValueText.Number(fallbackHeight) + " м" }
                    },
                    "Ж/б элементов надземной части в снимке не найдено."));
            return TepMethodResult.Warning(
                fallbackHeight,
                "Ж/б конструкции (код «" + prefix + "») не найдены: верхняя отметка взята по перекрытиям/кровле — "
                + "для точного значения подключите КЖ-модель.",
                fallbackTrace);
        }

        TepElementRecord topElement = concrete.OrderByDescending(element => element.MaxZMeters!.Value).First();
        double top = topElement.MaxZMeters!.Value;
        double height = top - baseline;
        TepTrace trace = TepTrace.FromSections(
            rule,
            BuildExtremeSection(context, concrete, element => element.MaxZMeters!.Value, descending: true),
            new TepTraceSection(
                "Формула",
                new[] { "Правило", "Значение" },
                new[]
                {
                    new[] { "Верхняя отметка ж/б", TepValueText.Elevation(top) },
                    new[] { "Отметка +0,000", baselineText },
                    new[] { "Высота НЧ", TepValueText.Number(height) + " м" }
                },
                "Элемент с верхней отметкой: " + context.GetDocumentTitle(topElement.DocumentKey)
                + ", Id " + topElement.ElementId + ", «" + (topElement.TypeName ?? topElement.CategoryName) + "»."));

        return height < 0
            ? TepMethodResult.Warning(height, "Верхняя отметка монолита ниже +0,000 — проверьте модель.", trace)
            : TepMethodResult.Calculated(height, trace);
    }

    private static (double Baseline, string Text) ResolveBaseline(TepCalculationContext context)
    {
        double? elevation = context.Floors.Find(1)?.ElevationMeters;
        if (elevation is null) return (0, "0,00 м (уровень 1-го этажа не найден, принят 0,000)");
        return (elevation.Value, TepValueText.Elevation(elevation.Value) + " (уровень 1-го этажа)");
    }

    private static TepTraceSection BuildExtremeSection(
        TepCalculationContext context,
        IReadOnlyList<TepElementRecord> elements,
        Func<TepElementRecord, double> value,
        bool descending)
    {
        IEnumerable<TepElementRecord> ordered = descending
            ? elements.OrderByDescending(value)
            : elements.OrderBy(value);
        var rows = ordered
            .Take(10)
            .Select(element => new[]
            {
                context.GetDocumentTitle(element.DocumentKey),
                element.ElementId.ToString(),
                element.CategoryName,
                element.TypeName ?? "—",
                element.TypeCode ?? "—",
                TepValueText.Number(value(element))
            })
            .ToList();
        return new TepTraceSection(
            "Элементы с крайними отметками (до 10)",
            new[] { "Документ", "Id", "Категория", "Тип", "Код", "Отметка, м" },
            rows,
            "Всего элементов: " + elements.Count + ".");
    }
}

/// <summary>
///     Высота подземной части: от низа фундаментной плиты (тип с кодом классификатора 08.01.01) до +0,000.
/// </summary>
public sealed class UndergroundPartHeightMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.HeightUndergroundPart;

    /// <inheritdoc />
    public string PositionId => "height-underground-part";

    /// <inheritdoc />
    public string DisplayName => "0,000 − низ фундаментной плиты (08.01.01)";

    /// <inheritdoc />
    public string Description => "Низ фундаментной плиты ищется по коду классификатора типа; высота — до отметки 1-го этажа.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        double baseline = context.Floors.Find(1)?.ElevationMeters ?? 0;
        string foundationCode = context.Settings.FoundationSlabTypeCode;
        List<TepElementRecord> slabs = context.Snapshot.Elements
            .Where(element => TepElementFilters.HasCode(element.TypeCode, foundationCode))
            .Where(element => element.MinZMeters is not null)
            .ToList();

        var rule = new TepTraceSection(
            "Правило",
            new[] { "Правило", "Значение" },
            new[]
            {
                new[] { "Отметка +0,000", TepValueText.Elevation(baseline) },
                new[] { "Фундаментная плита", "код типа «" + foundationCode + "»" },
                new[] { "Низ плиты", "минимальная нижняя отметка (MinZ) плит" },
                new[] { "Формула", "высота = +0,000 − низ ФП" }
            },
            "Если плит несколько, берётся самая низкая отметка низа.");

        if (slabs.Count == 0)
        {
            return TepMethodResult.NoData(
                "Не найдены элементы с кодом классификатора «" + foundationCode + "» (фундаментная плита). "
                + "Подключите КЖ-модель со связью или измените код в настройках.", rule);
        }

        var rows = slabs
            .OrderBy(element => element.MinZMeters!.Value)
            .Select(element => new[]
            {
                context.GetDocumentTitle(element.DocumentKey),
                element.ElementId.ToString(),
                element.CategoryName,
                element.TypeName ?? "—",
                element.TypeCode ?? "—",
                TepValueText.Number(element.MinZMeters!.Value)
            })
            .ToList();
        TepElementRecord lowest = slabs.OrderBy(element => element.MinZMeters!.Value).First();
        double bottom = lowest.MinZMeters!.Value;
        double height = baseline - bottom;
        TepTrace trace = TepTrace.FromSections(
            rule,
            new TepTraceSection(
                "Плиты с кодом «" + foundationCode + "»",
                new[] { "Документ", "Id", "Категория", "Тип", "Код", "Низ, м" },
                rows,
                "Всего плит: " + slabs.Count + "."),
            new TepTraceSection(
                "Формула",
                new[] { "Правило", "Значение" },
                new[]
                {
                    new[] { "Низ фундаментной плиты", TepValueText.Elevation(bottom) },
                    new[] { "Отметка +0,000", TepValueText.Elevation(baseline) },
                    new[] { "Высота ПЧ", TepValueText.Number(height) + " м" }
                },
                "Плита: " + context.GetDocumentTitle(lowest.DocumentKey) + ", Id " + lowest.ElementId
                + ", «" + (lowest.TypeName ?? lowest.CategoryName) + "»."));

        return height < 0
            ? TepMethodResult.Warning(height, "Низ фундаментной плиты выше +0,000 — проверьте модель.", trace)
            : TepMethodResult.Calculated(height, trace);
    }
}

/// <summary>
///     Площадь фундаментной плиты: сумма площадей элементов, у типа которых код классификатора 08.01.01.
/// </summary>
public sealed class FoundationSlabAreaMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.FoundationSlabArea;

    /// <inheritdoc />
    public string PositionId => "area-foundation-slab";

    /// <inheritdoc />
    public string DisplayName => "Σ площадей плит с кодом 08.01.01";

    /// <inheritdoc />
    public string Description => "Сумма вычисляемых площадей фундаментных плит (код классификатора типа 08.01.01).";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        string foundationCode = context.Settings.FoundationSlabTypeCode;
        List<TepElementRecord> slabs = context.Snapshot.Elements
            .Where(element => TepElementFilters.HasCode(element.TypeCode, foundationCode))
            .ToList();

        var rule = new TepTraceSection(
            "Правило",
            new[] { "Правило", "Значение" },
            new[]
            {
                new[] { "Фундаментная плита", "код классификатора типа «" + foundationCode + "»" },
                new[] { "Площадь", "вычисляемый параметр Revit «Площадь» элемента" }
            },
            "Суммируются все плиты во всех документах прогона (активный документ и загруженные связи).");

        if (slabs.Count == 0)
        {
            return TepMethodResult.NoData(
                "Не найдены элементы с кодом классификатора «" + foundationCode + "» (фундаментная плита). "
                + "Подключите КЖ-модель со связью или измените код в настройках.", rule);
        }

        var rows = new List<string[]>();
        double sum = 0;
        var missing = 0;
        foreach (TepElementRecord element in slabs.OrderBy(element => element.DocumentKey, StringComparer.Ordinal))
        {
            string areaText;
            if (element.AreaSquareMeters is double area)
            {
                sum += area;
                areaText = TepValueText.Number(area);
            }
            else
            {
                missing++;
                areaText = "нет площади";
            }

            rows.Add(new[]
            {
                context.GetDocumentTitle(element.DocumentKey),
                element.ElementId.ToString(),
                element.CategoryName,
                element.TypeName ?? "—",
                element.TypeCode ?? "—",
                areaText
            });
        }

        TepTrace trace = TepTrace.FromSections(
            rule,
            new TepTraceSection(
                "Плиты с кодом «" + foundationCode + "»",
                new[] { "Документ", "Id", "Категория", "Тип", "Код", "Площадь, м²" },
                rows,
                "Всего плит: " + slabs.Count + ", прочитано площадей: " + (slabs.Count - missing) + "."),
            new TepTraceSection(
                "Формула",
                new[] { "Правило", "Значение" },
                new[]
                {
                    new[] { "Сумма площадей", TepValueText.Number(sum) + " " + TepUnitText.Short(TepUnit.SquareMeter) },
                    new[] { "Плит без площади", missing.ToString() }
                },
                null));

        // Это же значение можно проверить в модели: по контурам фундаментных плит строятся
        // проверочные перекрытия (кнопка «Показать контур в модели»), элементы модели не выделяются.
        int[] foundationFloors = slabs
            .Where(element => element.Footprint is { Count: >= 3 })
            .Select(element => element.FloorNumber ?? FloorNumberParser.ParseLevelName(element.LevelName))
            .Where(floor => floor is not null)
            .Select(floor => floor!.Value)
            .Distinct()
            .OrderBy(floor => floor)
            .ToArray();

        if (missing == slabs.Count)
        {
            return TepMethodResult.NoData(
                "У найденных плит нет вычисляемой площади Revit — значение получить нельзя.", trace);
        }

        return missing > 0
            ? TepMethodResult.Warning(sum, "У части плит нет вычисляемой площади: " + missing + " — сумма неполная.", trace)
                .WithDemonstrableFloors(foundationFloors)
            : TepMethodResult.Calculated(sum, trace).WithDemonstrableFloors(foundationFloors);
    }
}
