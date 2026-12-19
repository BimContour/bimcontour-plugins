using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Строительный объём надземной (НЧ) или подземной (ПЧ) части. Объём считается **по внешнему
///     контуру** плиты — отверстия и внутренние вырезы не вычитаются: у каждого этажа берётся площадь
///     плиты по внешнему контуру × высота этажа (расстояние до следующего уровня; та же формула высоты,
///     что у позиции 12). Объёмы этажей измеряет Revit-слой
///     (<see cref="TepModelSnapshot.SlabVolumes" />): по контуру плиты строится проверочный
///     элемент-объём, кнопка «Показать контур в модели» выделяет их.
/// </summary>
public sealed class VolumeBySlabFloorsMethod : ITepPositionMethod
{
    private readonly bool _aboveGround;

    /// <summary>Создаёт метод объёма части здания.</summary>
    /// <param name="aboveGround">
    ///     <see langword="true" /> — объём НЧ (этажи &gt; 0), <see langword="false" /> — объём ПЧ (этажи &lt; 0).
    /// </param>
    public VolumeBySlabFloorsMethod(bool aboveGround)
    {
        _aboveGround = aboveGround;
    }

    /// <inheritdoc />
    public string Id => _aboveGround
        ? TepPositionCatalog.MethodIds.VolumeAboveSlabFloors
        : TepPositionCatalog.MethodIds.VolumeUndergroundSlabFloors;

    /// <inheritdoc />
    public string PositionId => _aboveGround ? "volume-above-ground" : "volume-underground";

    /// <inheritdoc />
    public string DisplayName => _aboveGround
        ? "Σ (площадь плиты КР этажа по внешнему контуру × высота этажа), НЧ"
        : "Площадь фундаментного перекрытия × Σ высот подземных этажей, ПЧ";

    /// <inheritdoc />
    public string Description => _aboveGround
        ? "Для каждого этажа: площадь плиты перекрытия КР по внешнему контуру (без отверстий и вырезов) × высота этажа; значение — сумма по этажам."
        : "Объём подземной части = площадь фундаментного перекрытия (плита нижнего подземного этажа, код 08.01.01) по внешнему контуру × сумма высот подземных этажей.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        List<TepFloorVolumeMeasure> volumes = context.Snapshot.SlabVolumes
            .Where(measure => _aboveGround ? measure.FloorNumber > 0 : measure.FloorNumber < 0)
            .OrderBy(measure => measure.FloorNumber)
            .ToList();
        if (volumes.Count == 0)
        {
            return TepMethodResult.NoData(
                _aboveGround
                    ? "Объёмы этажей НЧ не измерены: в модели нет плит перекрытия КР на уровнях надземных этажей."
                    : "Объёмы этажей ПЧ не измерены: в модели нет плит перекрытия КР (ФП) на уровнях подземных этажей.",
                TepTrace.Single(
                    "Правило",
                    new[] { "Правило", "Значение" },
                    new[]
                    {
                        new[] { "Плита этажа", "перекрытие КР (код «" + context.Settings.FloorSlabTypeCode + "»); на нижнем подземном уровне — ФП (код «" + context.Settings.FoundationSlabTypeCode + "»)" },
                        new[] { "Объём этажа", "площадь по внешнему контуру × высота этажа" },
                        new[] { "Высота этажа", "отметка следующего уровня − отметка уровня этого этажа" }
                    },
                    "Ни одной плиты нужных этажей в снимке не найдено — проверочные объёмы не построены."));
        }

        IReadOnlyList<int> floors = _aboveGround ? TepContourSupport.FloorsAbove(context) : TepContourSupport.FloorsUnderground(context);
        var measuredFloors = new HashSet<int>(volumes.Select(measure => measure.FloorNumber));
        List<int> missingFloors = floors.Where(floor => !measuredFloors.Contains(floor)).ToList();

        return _aboveGround
            ? CalculateAboveGround(context, volumes, missingFloors)
            : CalculateUnderground(context, volumes, missingFloors);
    }

    /// <summary>
    ///     НЧ: сумма по этажам «площадь плиты по внешнему контуру × высота этажа».
    /// </summary>
    private static TepMethodResult CalculateAboveGround(
        TepCalculationContext context,
        IReadOnlyList<TepFloorVolumeMeasure> volumes,
        List<int> missingFloors)
    {
        var rows = new List<string[]>();
        var approximate = new List<string>();
        double sum = 0;
        foreach (TepFloorVolumeMeasure measure in volumes)
        {
            double volume = measure.OuterContourAreaSquareMeters * measure.HeightMeters;
            sum += volume;
            if (!string.IsNullOrWhiteSpace(measure.Note)) approximate.Add(FloorNumberParser.Format(measure.FloorNumber));
            rows.Add(new[]
            {
                FloorNumberParser.Format(measure.FloorNumber),
                context.GetDocumentTitle(measure.DocumentKey),
                ElementIdsText(measure.ElementIds),
                TepValueText.Number(measure.OuterContourAreaSquareMeters),
                TepValueText.Number(measure.HeightMeters),
                TepValueText.Number(volume),
                measure.Note ?? "—"
            });
        }

        var sections = new List<TepTraceSection>
        {
            new(
                "Объёмы этажей НЧ",
                new[] { "Этаж", "Документ", "Id плиты", "Площадь по контуру, м²", "Высота этажа, м", "Объём этажа, м³", "Примечание" },
                rows,
                "Объём этажа = площадь плиты по внешнему контуру × высота этажа (расстояние до следующего уровня); отверстия и внутренние вырезы не вычитаются."),
            new(
                "Формула",
                new[] { "Правило", "Значение" },
                new[]
                {
                    new[] { "Формула", "Σ по этажам > 0 (площадь по внешнему контуру × высота этажа)" },
                    new[] { "Объём", TepValueText.Number(sum) + " " + TepUnitText.Short(TepUnit.CubicMeter) },
                    new[] { "Этажей учтено", volumes.Count.ToString() },
                    new[] { "Отверстия и вырезы", "не вычитаются — объём по большому контуру" },
                    new[] { "Проверочные элементы", "объёмы каждого этажа (кнопка «Показать контур в модели»)" }
                },
                null)
        };
        if (missingFloors.Count > 0) sections.Add(TepContourSupport.MissingPlateCandidatesSection(context, missingFloors));
        TepTrace trace = TepTrace.FromSections(sections.ToArray());

        List<int> demonstrable = volumes.Select(measure => measure.FloorNumber).ToList();
        if (missingFloors.Count > 0)
        {
            return TepMethodResult.Warning(
                    sum,
                    "Не найдены плиты у этажей: "
                    + string.Join(", ", missingFloors.Select(FloorNumberParser.Format))
                    + " — объём не учитывает эти этажи.",
                    trace)
                .WithDemonstrableFloors(demonstrable);
        }

        if (approximate.Count == 0)
        {
            return TepMethodResult.Calculated(sum, trace).WithDemonstrableFloors(demonstrable);
        }

        return TepMethodResult.Warning(
                sum,
                "У части этажей объём приблизительный (плита из связи / геометрия не прочитана): "
                + string.Join(", ", approximate) + ".",
                trace)
            .WithDemonstrableFloors(demonstrable);
    }

    /// <summary>
    ///     ПЧ: объём = площадь фундаментного перекрытия (плита нижнего подземного этажа, код 08.01.01)
    ///     по внешнему контуру × сумма высот подземных этажей.
    /// </summary>
    private static TepMethodResult CalculateUnderground(
        TepCalculationContext context,
        IReadOnlyList<TepFloorVolumeMeasure> volumes,
        List<int> missingFloors)
    {
        // Плита основания подземной части — измерение самого нижнего подземного этажа (это ФП:
        // своего перекрытия КР у нижнего этажа обычно нет).
        TepFloorVolumeMeasure foundation = volumes[0];
        double foundationArea = foundation.OuterContourAreaSquareMeters;
        double totalHeight = volumes.Sum(measure => measure.HeightMeters);
        double volume = foundationArea * totalHeight;

        var foundationRows = new[]
        {
            new[]
            {
                FloorNumberParser.Format(foundation.FloorNumber),
                context.GetDocumentTitle(foundation.DocumentKey),
                ElementIdsText(foundation.ElementIds),
                TepValueText.Number(foundationArea)
            }
        };

        var heightRows = volumes
            .Select(measure => new[]
            {
                FloorNumberParser.Format(measure.FloorNumber),
                TepValueText.Number(measure.HeightMeters),
                context.GetDocumentTitle(measure.DocumentKey)
            })
            .ToList();

        var sections = new List<TepTraceSection>
        {
            new(
                "Фундаментное перекрытие (плита основания ПЧ)",
                new[] { "Этаж", "Документ", "Id плиты", "Площадь по контуру, м²" },
                foundationRows,
                "Плита нижнего подземного этажа (фундаментная плита, код «" + context.Settings.FoundationSlabTypeCode
                + "») по внешнему контуру: отверстия и внутренние вырезы не вычитаются."),
            new TepTraceSection(
                "Высоты подземных этажей",
                new[] { "Этаж", "Высота этажа, м", "Документ" },
                heightRows,
                "Высота этажа — расстояние между уровнем этого этажа и следующим (для -1 следующий — 1-й этаж)."),
            new(
                "Формула",
                new[] { "Правило", "Значение" },
                new[]
                {
                    new[] { "Формула", "площадь фундаментного перекрытия × Σ высот подземных этажей" },
                    new[] { "Площадь ФП", TepValueText.Number(foundationArea) + " " + TepUnitText.Short(TepUnit.SquareMeter) },
                    new[] { "Σ высот", TepValueText.Number(totalHeight) + " " + TepUnitText.Short(TepUnit.Meter) },
                    new[] { "Объём ПЧ", TepValueText.Number(volume) + " " + TepUnitText.Short(TepUnit.CubicMeter) },
                    new[] { "Отверстия и вырезы", "не вычитаются — объём по большому контуру" },
                    new[] { "Проверочные элементы", "объёмы подземных этажей (кнопка «Показать контур в модели»)" }
                },
                null)
        };
        if (missingFloors.Count > 0) sections.Add(TepContourSupport.MissingPlateCandidatesSection(context, missingFloors));
        TepTrace trace = TepTrace.FromSections(sections.ToArray());

        List<int> demonstrable = volumes.Select(measure => measure.FloorNumber).ToList();
        if (missingFloors.Count > 0)
        {
            return TepMethodResult.Warning(
                    volume,
                    "Не найдены плиты у этажей: "
                    + string.Join(", ", missingFloors.Select(FloorNumberParser.Format))
                    + " — объём ПЧ не учитывает эти этажи.",
                    trace)
                .WithDemonstrableFloors(demonstrable);
        }

        return TepMethodResult.Calculated(volume, trace).WithDemonstrableFloors(demonstrable);
    }

    /// <summary>Id плит измерения строкой: у объединённой плиты этажа — через «+».</summary>
    private static string ElementIdsText(IReadOnlyList<long> elementIds) =>
        elementIds.Count == 0 ? "—" : string.Join("+", elementIds);
}
