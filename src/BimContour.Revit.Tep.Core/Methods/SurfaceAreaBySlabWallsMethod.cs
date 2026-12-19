using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Площадь поверхности зданий выше 0: по каждому надземному этажу берётся периметр стены,
///     построенной плагином по внешнему контуру плиты КР этого этажа (<see cref="TepModelSnapshot.SlabPerimeters" />)
///     высотой этажа, и умножается на высоту этажа — расстояние между уровнем этого этажа и следующим
///     уровнем Revit (без вычета 0,150 м и без привязки к низу/верху плит). «Кукушки» не моделируются
///     и не добавляются; подшивные потолки учитываются по методике.
/// </summary>
public sealed class SurfaceAreaBySlabWallsMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.SurfaceAreaSlabWalls;

    /// <inheritdoc />
    public string PositionId => "surface-area-above";

    /// <inheritdoc />
    public string DisplayName => "Σ (длина стены по плите КР этажа × расстояние до следующего уровня)";

    /// <inheritdoc />
    public string Description =>
        "Для каждого надземного этажа по внешнему контуру плиты КР строится стена высотой этажа, её длина умножается на высоту этажа = отметка следующего уровня − отметка этого уровня.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        IReadOnlyList<TepPlinthPerimeterMeasure> rings = context.Snapshot.SlabPerimeters;
        if (rings.Count == 0)
        {
            return TepMethodResult.NoData(
                "Периметры по плитам КР не измерены: в модели нет плит КР (код «"
                + context.Settings.FloorSlabTypeCode + "») на уровнях надземных этажей — поверхность посчитать не по чему.",
                TepTrace.Single(
                    "Правило",
                    new[] { "Правило", "Значение" },
                    new[]
                    {
                        new[] { "Плиты КР", "код типа «" + context.Settings.FloorSlabTypeCode + "» на уровне каждого надземного этажа" },
                        new[] { "Периметр этажа", "длина стены, построенной по внешнему контуру плиты КР" },
                        new[] { "Стена периметра", "по контуру плиты КР, высота — высота этажа (расстояние до следующего уровня)" },
                        new[] { "Высота этажа", "отметка следующего уровня − отметка уровня этого этажа" }
                    },
                    "Ни одной плиты КР надземных этажей в снимке не найдено."));
        }

        var rows = new List<string[]>();
        var missing = new List<string>();
        var approximate = new List<string>();
        double sum = 0;
        var demonstrable = new List<int>();

        foreach (TepPlinthPerimeterMeasure ring in rings.OrderBy(item => item.FloorNumber))
        {
            TepFloor? floor = context.Floors.Find(ring.FloorNumber);
            double? current = floor?.ElevationMeters;
            double? next = context.Floors.GetNextElevation(ring.FloorNumber);
            string heightText = "—";
            string surfaceText = "—";
            if (current is double currentElevation && next is double nextElevation)
            {
                double height = nextElevation - currentElevation;
                double surface = ring.PerimeterMeters * height;
                sum += surface;
                heightText = TepValueText.Number(height);
                surfaceText = TepValueText.Number(surface);
                demonstrable.Add(ring.FloorNumber);
            }
            else
            {
                missing.Add(FloorNumberParser.Format(ring.FloorNumber));
            }

            if (!string.IsNullOrWhiteSpace(ring.Note)) approximate.Add(FloorNumberParser.Format(ring.FloorNumber));

            rows.Add(new[]
            {
                FloorNumberParser.Format(ring.FloorNumber),
                context.GetDocumentTitle(ring.DocumentKey),
                ElementIdsText(ring.ElementIds),
                TepValueText.Number(ring.AreaSquareMeters),
                TepValueText.Number(ring.PerimeterMeters),
                current is double currentValue ? TepValueText.Elevation(currentValue) : "—",
                next is double nextValue ? TepValueText.Elevation(nextValue) : "—",
                heightText,
                surfaceText,
                ring.Note ?? "—"
            });
        }

        TepTrace trace = TepTrace.FromSections(
            new TepTraceSection(
                "Периметры плит КР и высоты этажей",
                new[]
                {
                    "Этаж", "Документ", "Id плиты", "Площадь плиты, м²", "Периметр (длина стены), м",
                    "Отметка уровня", "Отметка след. уровня", "Высота этажа, м", "Площадь поверхности, м²", "Примечание"
                },
                rows,
                "Периметр этажа — суммарная длина стен, построенных по внешнему контуру плиты КР; "
                + "высота этажа — расстояние между его уровнем и следующим уровнем Revit."),
            new TepTraceSection(
                "Формула",
                new[] { "Правило", "Значение" },
                new[]
                {
                    new[] { "Формула", "Σ по этажам > 0 (периметр плиты КР этажа × (отметка следующего уровня − отметка этажа))" },
                    new[] { "Стена периметра", "по контуру плиты КР, высота — высота этажа (расстояние до следующего уровня)" },
                    new[] { "Площадь поверхности", TepValueText.Number(sum) + " " + TepUnitText.Short(TepUnit.SquareMeter) },
                    new[] { "Кукушки", "не моделируются/не учитываются" },
                    new[] { "Подшивные потолки", "учитываются по методике" }
                },
                null));

        if (missing.Count == 0 && approximate.Count == 0)
        {
            return TepMethodResult.Calculated(sum, trace).WithDemonstrableFloors(demonstrable);
        }

        var reasons = new List<string>();
        if (missing.Count > 0)
            reasons.Add("не найден следующий уровень у этажей: " + string.Join(", ", missing) + " — они не учтены");
        if (approximate.Count > 0)
            reasons.Add("периметр измерен по контуру в плане у этажей: " + string.Join(", ", approximate)
                        + " — значение приблизительное");

        return missing.Count == rings.Count
            ? TepMethodResult.NoData(
                "Не удалось посчитать ни одного этажа: " + string.Join("; ", reasons) + ".", trace)
            : TepMethodResult.Warning(sum, char.ToUpperInvariant(reasons[0][0]) + reasons[0].Substring(1) + ".", trace)
                .WithDemonstrableFloors(demonstrable);
    }

    /// <summary>Id плит измерения строкой: у объединённой плиты этажа — через «+».</summary>
    private static string ElementIdsText(IReadOnlyList<long> elementIds) =>
        elementIds.Count == 0 ? "—" : string.Join("+", elementIds);
}
