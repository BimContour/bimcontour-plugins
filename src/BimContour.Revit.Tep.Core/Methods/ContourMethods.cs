using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Общие функции методов площадей/периметров: выбор этажа, проверочные таблицы, формула.
/// </summary>
internal static class TepContourSupport
{
    /// <summary>Надземные этажи в порядке возрастания номера.</summary>
    public static IReadOnlyList<int> FloorsAbove(TepCalculationContext context) =>
        context.Geometry.KnownFloors.Where(number => number > 0).OrderBy(number => number).ToList();

    /// <summary>Подземные этажи в порядке возрастания номера.</summary>
    public static IReadOnlyList<int> FloorsUnderground(TepCalculationContext context) =>
        context.Geometry.KnownFloors.Where(number => number < 0).OrderBy(number => number).ToList();

    /// <summary>Этаж уровня цоколя: 1-й, иначе ближайший надземный этаж с контуром.</summary>
    public static int? PlinthFloor(TepCalculationContext context)
    {
        if (context.Geometry.GetContour(1).HasValue) return 1;
        foreach (int floor in FloorsAbove(context))
        {
            if (context.Geometry.GetContour(floor).HasValue) return floor;
        }

        return null;
    }

    /// <summary>Этаж уровня подземной части: -1-й, иначе ближайший к нулю подземный этаж с контуром.</summary>
    public static int? UndergroundLevelFloor(TepCalculationContext context)
    {
        if (context.Geometry.GetContour(-1).HasValue) return -1;
        foreach (int floor in FloorsUnderground(context).OrderByDescending(number => number))
        {
            if (context.Geometry.GetContour(floor).HasValue) return floor;
        }

        return null;
    }

    /// <summary>Документы контура для проверочной таблицы.</summary>
    public static string DocumentsText(TepCalculationContext context, TepFloorContour contour) =>
        contour.DocumentKeys.Count == 0
            ? "—"
            : string.Join(", ", contour.DocumentKeys.Select(context.GetDocumentTitle));

    /// <summary>
    ///     Диагностика, когда плита КР в уровне ПЧ не найдена: какие плиты КР вообще есть в снимке
    ///     (корпус уже отфильтрован) — этаж, имя уровня, площадь, документ.
    /// </summary>
    public static TepTraceSection CandidatesSection(TepCalculationContext context)
    {
        string slabCode = (context.Settings.FloorSlabTypeCode ?? string.Empty).Trim();
        var rows = new List<string[]>();
        foreach (TepElementRecord element in context.Snapshot.Elements)
        {
            if (element.Kind != TepElementKind.Floor) continue;
            if (!string.Equals((element.TypeCode ?? string.Empty).Trim(), slabCode, StringComparison.OrdinalIgnoreCase)) continue;
            if (rows.Count >= 20) break;

            rows.Add(new[]
            {
                element.FloorNumber is int floor ? FloorNumberParser.Format(floor) : "—",
                element.LevelName ?? "—",
                element.TypeCode ?? "—",
                TepValueText.Number(element.AreaSquareMeters ?? 0),
                element.ElementId.ToString(),
                context.GetDocumentTitle(element.DocumentKey)
            });
        }

        return new TepTraceSection(
            "Плиты КР в снимке (для проверки)",
            new[] { "Этаж (параметр)", "Имя уровня", "Код", "Площадь, м²", "Id", "Документ" },
            rows,
            rows.Count == 0
                ? "В снимке выбранного корпуса нет плит перекрытия КР с кодом «" + slabCode + "»."
                : "Показаны первые 20 плит КР снимка; этаж — из параметра «Demo_Номер этажа», имя уровня — из Revit.");
    }

    /// <summary>
    ///     Измерение плиты КР уровня ПЧ по снимку целиком (как позиции 13/14): объём этажа несёт площадь
    ///     своей плиты КР. Уровень — -1, иначе ближайший к нулю подземный этаж с измерением. Нужен, когда
    ///     в снимке выбранного корпуса плиты КР не нашлось, а плита измерена Revit-слоем.
    /// </summary>
    public static TepFloorVolumeMeasure? UndergroundLevelVolume(TepCalculationContext context)
    {
        IReadOnlyList<TepFloorVolumeMeasure> volumes = context.Snapshot.SlabVolumes
            .Where(measure => measure.FloorNumber < 0)
            .OrderByDescending(measure => measure.FloorNumber)
            .ToList();
        return volumes.FirstOrDefault(measure => measure.FloorNumber == -1) ?? volumes.FirstOrDefault();
    }

    /// <summary>Проверочная таблица «этаж → площадь плиты КР» по измерениям объёма (позиции 13/14).</summary>
    public static TepTraceSection VolumeMeasuresSection(
        TepCalculationContext context,
        IReadOnlyList<TepFloorVolumeMeasure> measures)
    {
        var rows = new List<string[]>();
        foreach (TepFloorVolumeMeasure measure in measures.OrderByDescending(item => item.FloorNumber))
        {
            rows.Add(new[]
            {
                FloorNumberParser.Format(measure.FloorNumber),
                context.GetDocumentTitle(measure.DocumentKey),
                measure.ElementIds.Count == 0 ? "—" : string.Join("+", measure.ElementIds),
                TepValueText.Number(measure.AreaSquareMeters),
                TepValueText.Number(measure.HeightMeters),
                measure.Note ?? "—"
            });
        }

        return new TepTraceSection(
            "Плиты КР этажей (измерения)",
            new[] { "Этаж", "Документ", "Id плит", "Площадь плиты, м²", "Высота этажа, м", "Примечание" },
            rows,
            "Плита перекрытия КР этажа измерена Revit-слоем по всему снимку (активный документ и связи) — это та же плита, по которой строятся проверочные объёмы позиций 13/14; стены в площадь не входят.");
    }

    /// <summary>
    ///     Диагностика по этажам, у которых не нашлось плиты этажа: какие плиты/кровли/ФП вообще есть
    ///     на этих этажах в снимке — чтобы было видно, почему объём/площадь этажа не посчитаны.
    /// </summary>
    public static TepTraceSection MissingPlateCandidatesSection(
        TepCalculationContext context,
        IReadOnlyList<int> floors)
    {
        var rows = new List<string[]>();
        foreach (TepElementRecord element in context.Snapshot.Elements)
        {
            if (!IsPlateCandidateKind(element.Kind)) continue;
            int? floorNumber = element.FloorNumber ?? FloorNumberParser.ParseLevelName(element.LevelName);
            if (floorNumber is null || !floors.Contains(floorNumber.Value)) continue;
            if (rows.Count >= 30) break;

            rows.Add(new[]
            {
                FloorNumberParser.Format(floorNumber.Value),
                element.CategoryName,
                KindTitle(element.Kind),
                element.TypeCode ?? "—",
                TepValueText.Number(element.AreaSquareMeters ?? 0),
                element.ElementId.ToString(),
                context.GetDocumentTitle(element.DocumentKey)
            });
        }

        return new TepTraceSection(
            "Плиты на этажах без плиты этажа (для проверки)",
            new[] { "Этаж", "Категория", "Вид", "Код", "Площадь, м²", "Id", "Документ" },
            rows,
            rows.Count == 0
                ? "На этажах без плиты этажа нет ни перекрытий, ни кровли, ни фундаментных плит с площадью."
                : "Показаны первые 30 элементов; плита этажа выбирается по коду перекрытия КР («"
                  + (context.Settings.FloorSlabTypeCode ?? "—") + "»), а на нижнем подземном этаже — по коду ФП («"
                  + (context.Settings.FoundationSlabTypeCode ?? "—") + "»); остальные плиты в объём/площадь не берутся.");
    }

    private static bool IsPlateCandidateKind(TepElementKind kind) =>
        kind == TepElementKind.Floor || kind == TepElementKind.Roof || kind == TepElementKind.FoundationSlab;

    private static string KindTitle(TepElementKind kind) => kind switch
    {
        TepElementKind.Floor => "перекрытие",
        TepElementKind.Roof => "кровля",
        TepElementKind.FoundationSlab => "ФП",
        _ => kind.ToString()
    };

    /// <summary>
    ///     Плита КР уровня ПЧ: плита этажа (наибольшая плита перекрытия КР и присоединённые к ней
    ///     близкие плиты) выбранного подземного уровня. Уровень ПЧ — -1, иначе ближайший к нулю
    ///     подземный этаж, у которого есть плита КР.
    /// </summary>
    public static TepSlabPlate? UndergroundLevelPlate(
        TepCalculationContext context,
        out IReadOnlyList<TepSlabPlate> plates)
    {
        plates = Array.Empty<TepSlabPlate>();
        IReadOnlyList<int> floors = FloorsUnderground(context);
        if (floors.Count == 0) return null;

        plates = TepSlabPlateSelector.Select(context.Snapshot, context.Settings, floors);
        TepSlabPlate? level = plates.FirstOrDefault(plate => plate.FloorNumber == -1);
        return level ?? plates.OrderByDescending(plate => plate.FloorNumber).FirstOrDefault();
    }

    /// <summary>
    ///     Проверочная таблица «этаж → плита КР» для позиции 2: id плит, площадь, документ.
    ///     Площадь перекрытия берётся по плите этажа, а не по контуру ГНС (стены не учитываются).
    /// </summary>
    public static TepTraceSection PlateSelectionSection(
        TepCalculationContext context,
        IEnumerable<int> floors,
        IReadOnlyList<TepSlabPlate> plates)
    {
        var byFloor = new Dictionary<int, TepSlabPlate>();
        foreach (TepSlabPlate plate in plates) byFloor[plate.FloorNumber] = plate;

        var headers = new List<string> { "Этаж", "Отметка уровня", "Площадь плиты КР, м²", "Плит", "Id плит", "Документ" };
        var rows = new List<string[]>();
        foreach (int floorNumber in floors)
        {
            TepFloor? floor = context.Floors.Find(floorNumber);
            string elevationText = floor?.ElevationMeters is double elevation ? TepValueText.Elevation(elevation) : "—";
            if (!byFloor.TryGetValue(floorNumber, out TepSlabPlate? plate))
            {
                rows.Add(new[] { FloorNumberParser.Format(floorNumber), elevationText, "—", "0", "—", "—" });
                continue;
            }

            rows.Add(new[]
            {
                FloorNumberParser.Format(floorNumber),
                elevationText,
                TepValueText.Number(plate.AreaSquareMeters),
                plate.Members.Count.ToString(),
                string.Join("+", plate.Members.Select(member => member.ElementId)),
                context.GetDocumentTitle(plate.Anchor.DocumentKey)
            });
        }

        return new TepTraceSection(
            "Плиты КР подземных этажей",
            headers.ToArray(),
            rows,
            "Плита этажа — наибольшая плита перекрытия КР (код «" + context.Settings.FloorSlabTypeCode
            + "») уровня и присоединённые к ней близкие неперекрывающиеся плиты; площадь — сумма площадей плит. Стены в площадь не входят.");
    }

    /// <summary>
    ///     Проверочная таблица «этаж → площадь перекрытий» для позиций 4/5: площадь берётся по плитам
    ///     этажа (перекрытия, кровля, фундаментная плита), полосы стен и панелей витража в неё не входят.
    /// </summary>
    public static TepTraceSection PlateAreasSection(TepCalculationContext context, IEnumerable<int> floors)
    {
        var headers = new List<string>
        {
            "Этаж", "Отметка уровня", "Площадь перекрытий, м²", "Плит", "ФП", "Документы"
        };

        var rows = new List<string[]>();
        foreach (int floorNumber in floors)
        {
            TepFloorContour contour = context.Geometry.GetContour(floorNumber);
            TepFloor? floor = context.Floors.Find(floorNumber);
            var cells = new List<string>
            {
                FloorNumberParser.Format(floorNumber),
                floor?.ElevationMeters is double elevation ? TepValueText.Elevation(elevation) : "—",
                contour.PlatesAreaSquareMeters > 0 ? TepValueText.Number(contour.PlatesAreaSquareMeters) : "—",
                contour.SlabCount.ToString(),
                contour.HasValue ? contour.FoundationSlabCount.ToString() : "—",
                contour.PlatesAreaSquareMeters > 0 ? DocumentsText(context, contour) : "—"
            };
            rows.Add(cells.ToArray());
        }

        return new TepTraceSection(
            "Площади перекрытий по этажам",
            headers.ToArray(),
            rows,
            "Площадь перекрытий — объединение контуров плит перекрытия/кровли и фундаментной плиты этажа; "
            + "полосы стен и панелей витража (включая фасадные) в площадь не входят.");
    }

    /// <summary>
    ///     Проверочная таблица «этаж → отметка, высота (опционально), площадь, периметр, состав контура».
    /// </summary>
    public static TepTraceSection FloorsSection(TepCalculationContext context, IEnumerable<int> floors, bool includeHeights)
    {
        var headers = new List<string>
        {
            "Этаж", "Отметка уровня", "Площадь ГНС, м²", "Периметр ГНС, м",
            "Плит", "ФП", "Стен/панелей", "Коды стен/панелей", "Контуров", "Дворов", "Источник", "Документы"
        };
        if (includeHeights)
        {
            headers.Insert(2, "Высота, м");
            headers.Insert(3, "Источник высоты");
        }

        var rows = new List<string[]>();
        foreach (int floorNumber in floors)
        {
            TepFloorContour contour = context.Geometry.GetContour(floorNumber);
            TepFloor? floor = context.Floors.Find(floorNumber);
            var cells = new List<string>
            {
                FloorNumberParser.Format(floorNumber),
                floor?.ElevationMeters is double elevation ? TepValueText.Elevation(elevation) : "—"
            };
            if (includeHeights)
            {
                TepFloorHeight height = TepFloorHeights.Resolve(context, floorNumber);
                cells.Add(height.HeightMeters is double value ? TepValueText.Number(value) : "—");
                cells.Add(height.HeightMeters is null ? "—" : height.Source);
            }

            cells.Add(contour.HasValue ? TepValueText.Number(contour.AreaSquareMeters) : "—");
            cells.Add(contour.HasValue ? TepValueText.Number(contour.PerimeterMeters) : "—");
            cells.Add(contour.SlabCount.ToString());
            cells.Add(contour.HasValue ? contour.FoundationSlabCount.ToString() : "—");
            cells.Add(contour.WallCount.ToString());
            cells.Add(WallCodesText(contour));
            cells.Add(contour.HasValue ? contour.OuterContourCount.ToString() : "—");
            cells.Add(contour.HasValue ? contour.HoleCount.ToString() : "—");
            cells.Add(contour.SourceText);
            cells.Add(contour.HasValue ? DocumentsText(context, contour) : "—");
            rows.Add(cells.ToArray());
        }

        return new TepTraceSection(
            "Контуры ГНС по этажам",
            headers.ToArray(),
            rows,
            "Площадь — внутри внешнего контура объединения плит, фундаментной плиты, стен и панелей витража этажа; "
            + "периметр — длина внешнего контура. Стены и панели витража отбираются по кодам классификатора для части здания: "
            + "ПЧ — стены КР, НЧ — фасад (11.0: стены и панели витража, см. «Настройки»).");
    }

    /// <summary>
    ///     Стены и панели витража контура по кодам классификатора в одну ячейку: до трёх самых частых кодов со счётчиком.
    /// </summary>
    private static string WallCodesText(TepFloorContour contour)
    {
        if (contour.WallTypeCodes.Count == 0) return "—";

        const int shown = 3;
        var parts = contour.WallTypeCodes
            .Take(shown)
            .Select(item => item.Code + " ×" + item.Count.ToString())
            .ToList();
        if (contour.WallTypeCodes.Count > shown) parts.Add("…");
        return string.Join(", ", parts);
    }

    /// <summary>Проверочная таблица «документ → этажи/элементы» для контуров.</summary>
    public static TepTraceSection SourcesSection(TepCalculationContext context, IEnumerable<TepFloorContour> contours)
    {
        var keys = contours.SelectMany(contour => contour.DocumentKeys).Distinct(StringComparer.Ordinal).ToList();
        var rows = keys
            .Select(key => new[] { context.GetDocumentTitle(key), key })
            .ToList();
        return new TepTraceSection(
            "Документы-источники геометрии",
            new[] { "Документ", "Ключ" },
            rows,
            "Контуры строятся по плитам перекрытия/кровли и полосам стен и панелей витража активного документа и загруженных связей.");
    }

    /// <summary>
    ///     Периметр НЧ по контуру ГНС в уровне цоколя: суммарная длина внешних контуров объединения
    ///     плит, стен и панелей витража этажа. Альтернативный расчёт позиции 6 (основной — стена, построенная по
    ///     периметру плиты КР 1-го этажа): используется как фолбэк, когда плиты КР 1-го этажа нет или
    ///     стену построить нельзя.
    /// </summary>
    public static TepMethodResult CalculatePlinthContourPerimeter(TepCalculationContext context)
    {
        IReadOnlyList<int> floors = FloorsAbove(context);
        int? floorNumber = PlinthFloor(context);
        if (floorNumber is null)
        {
            return TepMethodResult.NoData(
                "Не найден надземный этаж с контуром ГНС.",
                FloorsSection(context, floors, includeHeights: false));
        }

        TepFloorContour contour = context.Geometry.GetContour(floorNumber.Value);
        TepTrace trace = TepTrace.FromSections(
            FloorsSection(context, floors, includeHeights: false),
            FormulaSection(
                "Периметр внешнего контура",
                "Σ длины внешних контуров ГНС этажа",
                ("Этаж", FloorNumberParser.Format(floorNumber.Value)),
                ("Периметр", TepValueText.Number(contour.PerimeterMeters) + " " + TepUnitText.Short(TepUnit.Meter)),
                ("Контуров", contour.OuterContourCount.ToString())));

        return TepMethodResult.Calculated(contour.PerimeterMeters, trace, contour.Note)
            .WithDemonstrableFloors(new[] { floorNumber.Value });
    }

    /// <summary>
    ///     Периметр ПЧ по контуру ГНС в уровне ПЧ: суммарная длина внешних контуров объединения плит,
    ///     стен и панелей витража подземного этажа. Альтернативный расчёт позиции 7 (основной — стена, построенная
    ///     по периметру плиты КР уровня ПЧ): используется как фолбэк, когда плиты уровня ПЧ нет или
    ///     стену по её контуру построить нельзя.
    /// </summary>
    public static TepMethodResult CalculateUndergroundContourPerimeter(TepCalculationContext context)
    {
        IReadOnlyList<int> floors = FloorsUnderground(context);
        int? floorNumber = UndergroundLevelFloor(context);
        if (floorNumber is null)
        {
            return TepMethodResult.NoData(
                "Не найден подземный этаж с контуром ГНС.",
                FloorsSection(context, floors, includeHeights: false));
        }

        TepFloorContour contour = context.Geometry.GetContour(floorNumber.Value);
        TepTrace trace = TepTrace.FromSections(
            FloorsSection(context, floors, includeHeights: false),
            FormulaSection(
                "Периметр внешнего контура",
                "Σ длины внешних контуров ГНС этажа",
                ("Этаж", FloorNumberParser.Format(floorNumber.Value)),
                ("Периметр", TepValueText.Number(contour.PerimeterMeters) + " " + TepUnitText.Short(TepUnit.Meter)),
                ("Контуров", contour.OuterContourCount.ToString())));

        return TepMethodResult.Calculated(contour.PerimeterMeters, trace, contour.Note)
            .WithDemonstrableFloors(new[] { floorNumber.Value });
    }

    /// <summary>Проверочная таблица с формулой и выбранным этажом.</summary>
    public static TepTraceSection FormulaSection(string title, string formula, params (string Label, string Value)[] values)
    {
        var rows = new List<string[]> { new[] { "Формула", formula } };
        foreach ((string label, string value) in values) rows.Add(new[] { label, value });
        return new TepTraceSection(title, new[] { "Правило", "Значение" }, rows, null);
    }
}

/// <summary>
///     Площадь застройки по ГНС в уровне цоколя: площадь внутри внешнего контура этажа цоколя.
/// </summary>
public sealed class PlinthAreaMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.FootprintAreaPlinth;

    /// <inheritdoc />
    public string PositionId => "area-building-footprint";

    /// <inheritdoc />
    public string DisplayName => "Внешний контур этажа цоколя (плиты + стены/панели витража)";

    /// <inheritdoc />
    public string Description => "Объединение контуров плит, фундаментной плиты, стен и панелей витража этажа, внешняя граница; площадь внутри внешнего контура.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        int? floorNumber = TepContourSupport.PlinthFloor(context);
        if (floorNumber is null)
        {
            return TepMethodResult.NoData(
                "Не найден надземный этаж с контуром ГНС — в модели нет плит, стен или панелей витража с геометрией для этажей выше 0.",
                TepContourSupport.FloorsSection(context, TepContourSupport.FloorsAbove(context), includeHeights: false));
        }

        TepFloorContour contour = context.Geometry.GetContour(floorNumber.Value);
        TepTrace trace = TepTrace.FromSections(
            TepContourSupport.FloorsSection(context, TepContourSupport.FloorsAbove(context), includeHeights: false),
            TepContourSupport.FormulaSection(
                "Выбор уровня цоколя",
                "площадь внутри внешнего контура ГНС этажа цоколя",
                ("Этаж цоколя", FloorNumberParser.Format(floorNumber.Value)),
                ("Площадь", TepValueText.Number(contour.AreaSquareMeters) + " " + TepUnitText.Short(TepUnit.SquareMeter)),
                ("Контуров", contour.OuterContourCount.ToString()),
                ("Дворов/дырок (не вычитаются)", contour.HoleCount.ToString())));

        return TepMethodResult.Calculated(contour.AreaSquareMeters, trace, contour.Note)
            .WithDemonstrableFloors(new[] { floorNumber.Value });
    }
}

/// <summary>
///     Площадь подземной части в уровне ПЧ: площадь плиты перекрытия КР этого уровня (плита этажа —
///     наибольшая плита КР и присоединённые к ней близкие плиты). Стены и контур ГНС не учитываются.
/// </summary>
public sealed class UndergroundLevelAreaMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.FootprintAreaUnderground;

    /// <inheritdoc />
    public string PositionId => "area-underground-level";

    /// <inheritdoc />
    public string DisplayName => "Площадь плиты перекрытия КР в уровне ПЧ";

    /// <inheritdoc />
    public string Description => "Площадь плиты перекрытия КР (плита этажа) в уровне ПЧ; стены в площадь не входят.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        // Площадь подземной части в уровне ПЧ — площадь плиты перекрытия КР: та же плита, по которой
        // считаются объёмы позиций 13/14 (Revit-слой измеряет её по всей модели, включая фундаментную
        // плиту нижнего подземного этажа). Контур ГНС со стенами здесь не участвует.
        TepFloorVolumeMeasure? volume = TepContourSupport.UndergroundLevelVolume(context);
        if (volume is not null)
        {
            var undergroundVolumes = context.Snapshot.SlabVolumes
                .Where(measure => measure.FloorNumber < 0)
                .ToList();
            TepTrace trace = TepTrace.FromSections(
                TepContourSupport.VolumeMeasuresSection(context, undergroundVolumes),
                TepContourSupport.FormulaSection(
                    "Площадь плиты перекрытия КР",
                    "площадь плиты этажа (перекрытие КР) в уровне ПЧ",
                    ("Этаж ПЧ", FloorNumberParser.Format(volume.FloorNumber)),
                    ("Id плит", volume.ElementIds.Count == 0 ? "—" : string.Join("+", volume.ElementIds)),
                    ("Документ", context.GetDocumentTitle(volume.DocumentKey)),
                    ("Площадь", TepValueText.Number(volume.AreaSquareMeters) + " " + TepUnitText.Short(TepUnit.SquareMeter))));

            return string.IsNullOrWhiteSpace(volume.Note)
                ? TepMethodResult.Calculated(volume.AreaSquareMeters, trace).WithDemonstrableFloors(new[] { volume.FloorNumber })
                : TepMethodResult.Warning(volume.AreaSquareMeters, volume.Note!, trace).WithDemonstrableFloors(new[] { volume.FloorNumber });
        }

        // Плита не измерена Revit-слоем — пробуем выбрать её по снимку.
        IReadOnlyList<int> floors = TepContourSupport.FloorsUnderground(context);
        TepSlabPlate? plate = TepContourSupport.UndergroundLevelPlate(context, out IReadOnlyList<TepSlabPlate> plates);
        TepTraceSection section = TepContourSupport.PlateSelectionSection(context, floors, plates);
        if (plate is null)
        {
            return TepMethodResult.NoData(
                "Не найдена плита перекрытия КР (код «" + context.Settings.FloorSlabTypeCode
                + "») на подземных этажах — площадь плиты в уровне ПЧ не измерить. Проверьте код перекрытия КР "
                + "в настройках и загруженность КЖ-связи.",
                TepTrace.FromSections(section, TepContourSupport.CandidatesSection(context)));
        }

        string plateIds = string.Join("+", plate.Members.Select(member => member.ElementId));
        TepTrace traceByPlate = TepTrace.FromSections(
            section,
            TepContourSupport.FormulaSection(
                "Площадь плиты перекрытия КР",
                "площадь плиты этажа (перекрытие КР) в уровне ПЧ",
                ("Этаж ПЧ", FloorNumberParser.Format(plate.FloorNumber)),
                ("Плит в плите", plate.Members.Count.ToString()),
                ("Id плит", plateIds),
                ("Документ", context.GetDocumentTitle(plate.Anchor.DocumentKey)),
                ("Площадь", TepValueText.Number(plate.AreaSquareMeters) + " " + TepUnitText.Short(TepUnit.SquareMeter))));

        return TepMethodResult.Calculated(plate.AreaSquareMeters, traceByPlate);
    }
}

/// <summary>
///     Суммарная площадь перекрытий части здания по этажам: сумма площадей перекрытий (плит этажей),
///     без полос стен и панелей витража — см. <see cref="TepFloorContour.PlatesAreaSquareMeters" />.
/// </summary>
public sealed class FloorAreaSumMethod : ITepPositionMethod
{
    private readonly bool _aboveGround;

    /// <summary>Создаёт метод суммирования площадей этажей.</summary>
    public FloorAreaSumMethod(bool aboveGround)
    {
        _aboveGround = aboveGround;
    }

    /// <inheritdoc />
    public string Id => _aboveGround ? TepPositionCatalog.MethodIds.FloorAreaAbove : TepPositionCatalog.MethodIds.FloorAreaUnderground;

    /// <inheritdoc />
    public string PositionId => _aboveGround ? "area-above-ground" : "area-underground";

    /// <inheritdoc />
    public string DisplayName => _aboveGround ? "Σ площадей перекрытий этажей НЧ" : "Σ площадей перекрытий этажей ПЧ";

    /// <inheritdoc />
    public string Description => "Сумма площадей перекрытий (плит этажей) части здания; стены в площадь не входят, "
                                 + "этажи без перекрытий перечисляются в проверке.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        IReadOnlyList<int> floors = _aboveGround ? TepContourSupport.FloorsAbove(context) : TepContourSupport.FloorsUnderground(context);
        IReadOnlyList<TepFloorVolumeMeasure> measures = context.Snapshot.SlabVolumes
            .Where(measure => _aboveGround ? measure.FloorNumber > 0 : measure.FloorNumber < 0)
            .OrderBy(measure => measure.FloorNumber)
            .ToList();

        // Основной путь — площади плит этажей из измерений объёма (позиции 13/14): это площадь
        // перекрытия КР (на нижнем подземном этаже — фундаментной плиты), стены в неё не входят.
        if (measures.Count > 0)
        {
            double sum = measures.Sum(measure => measure.AreaSquareMeters);
            var measuredFloors = new HashSet<int>(measures.Select(measure => measure.FloorNumber));
            List<int> missingFloors = floors.Where(floor => !measuredFloors.Contains(floor)).ToList();

            var sections = new List<TepTraceSection>
            {
                TepContourSupport.VolumeMeasuresSection(context, measures),
                TepContourSupport.FormulaSection(
                    "Сумма площадей перекрытий",
                    "Σ площадь плиты КР этажа по этажам части здания",
                    ("Этажей с плитами", measures.Count + " из " + floors.Count),
                    ("Сумма площадей", TepValueText.Number(sum) + " " + TepUnitText.Short(TepUnit.SquareMeter)),
                    ("Этажи без плит", missingFloors.Count == 0
                        ? "нет"
                        : string.Join(", ", missingFloors.Select(FloorNumberParser.Format))))
            };
            if (missingFloors.Count > 0) sections.Add(TepContourSupport.MissingPlateCandidatesSection(context, missingFloors));
            TepTrace trace = TepTrace.FromSections(sections.ToArray());

            return missingFloors.Count == 0
                ? TepMethodResult.Calculated(sum, trace)
                    .WithDemonstrableFloors(measures.Select(measure => measure.FloorNumber).ToList())
                : TepMethodResult.Warning(
                    sum,
                    "Не найдены плиты перекрытий у этажей: "
                    + string.Join(", ", missingFloors.Select(FloorNumberParser.Format))
                    + " — сумма не учитывает эти этажи.",
                    trace)
                    .WithDemonstrableFloors(measures.Select(measure => measure.FloorNumber).ToList());
        }

        return CalculateByContours(context, floors);
    }

    /// <summary>
    ///     Запасной путь без измерений Revit-слоя (например, в юнит-тестах Core): сумма площадей
    ///     объединения плит этажей из контуров.
    /// </summary>
    private TepMethodResult CalculateByContours(TepCalculationContext context, IReadOnlyList<int> floors)
    {
        TepTraceSection section = TepContourSupport.PlateAreasSection(context, floors);
        if (floors.Count == 0)
        {
            return TepMethodResult.NoData(
                _aboveGround ? "В модели нет надземных этажей." : "В модели нет подземных этажей.",
                section);
        }

        var missing = new List<int>();
        double sum = 0;
        var used = new List<TepFloorContour>();
        foreach (int floorNumber in floors)
        {
            TepFloorContour contour = context.Geometry.GetContour(floorNumber);
            if (contour.PlatesAreaSquareMeters <= 0)
            {
                missing.Add(floorNumber);
                continue;
            }

            sum += contour.PlatesAreaSquareMeters;
            used.Add(contour);
        }

        if (used.Count == 0)
        {
            return TepMethodResult.NoData(
                "Ни у одного этажа не найдены перекрытия с площадью — проверьте плиты и параметр этажа.", section);
        }

        int[] demonstrable = used.Select(contour => contour.FloorNumber).ToArray();

        TepTrace trace = TepTrace.FromSections(
            section,
            TepContourSupport.SourcesSection(context, used),
            TepContourSupport.FormulaSection(
                "Сумма площадей перекрытий",
                "Σ площадь перекрытий этажа по этажам части здания",
                ("Этажей с перекрытиями", used.Count + " из " + floors.Count),
                ("Сумма площадей", TepValueText.Number(sum) + " " + TepUnitText.Short(TepUnit.SquareMeter)),
                ("Этажи без перекрытий", missing.Count == 0 ? "нет" : string.Join(", ", missing.Select(FloorNumberParser.Format)))));

        if (missing.Count > 0)
        {
            return TepMethodResult.Warning(
                    sum, "Не найдены перекрытия у этажей: " + string.Join(", ", missing.Select(FloorNumberParser.Format))
                         + " — сумма не учитывает эти этажи.", trace)
                .WithDemonstrableFloors(demonstrable);
        }

        return TepMethodResult.Calculated(sum, trace).WithDemonstrableFloors(demonstrable);
    }
}

/// <summary>
///     Периметр ГНС в уровне цоколя (НЧ) или ПЧ.
/// </summary>
public sealed class FloorPerimeterMethod : ITepPositionMethod
{
    private readonly bool _aboveGround;

    /// <summary>Создаёт метод периметра.</summary>
    public FloorPerimeterMethod(bool aboveGround)
    {
        _aboveGround = aboveGround;
    }

    /// <inheritdoc />
    public string Id => _aboveGround ? TepPositionCatalog.MethodIds.FootprintPerimeterAbove : TepPositionCatalog.MethodIds.FootprintPerimeterUnderground;

    /// <inheritdoc />
    public string PositionId => _aboveGround ? "perimeter-above-ground" : "perimeter-underground";

    /// <inheritdoc />
    public string DisplayName => _aboveGround ? "Периметр контура ГНС в уровне цоколя" : "Периметр контура в уровне ПЧ";

    /// <inheritdoc />
    public string Description => _aboveGround
        ? "Длина внешнего контура ГНС этажа цоколя (альтернативный расчёт позиции 6: основной — стена по периметру плиты КР 1-го этажа)."
        : "Длина внешнего контура ГНС выбранного этажа подземной части.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        if (_aboveGround) return TepContourSupport.CalculatePlinthContourPerimeter(context);
        return TepContourSupport.CalculateUndergroundContourPerimeter(context);
    }
}

/// <summary>
///     Площадь поверхности зданий выше 0: сумма по надземным этажам (периметр ГНС × высота этажа).
/// </summary>
public sealed class SurfaceAreaAboveMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.SurfaceAreaAbove;

    /// <inheritdoc />
    public string PositionId => "surface-area-above";

    /// <inheritdoc />
    public string DisplayName => "Σ (периметр ГНС этажа × высота этажа)";

    /// <inheritdoc />
    public string Description => "Площадь фасадной поверхности надземной части: по каждому этажу периметр ГНС × высота этажа.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        IReadOnlyList<int> floors = TepContourSupport.FloorsAbove(context);
        TepTraceSection section = TepContourSupport.FloorsSection(context, floors, includeHeights: true);
        if (floors.Count == 0)
        {
            return TepMethodResult.NoData("В модели нет надземных этажей.", section);
        }

        double sum = 0;
        var missing = new List<string>();
        var demonstrable = new List<int>();
        foreach (int floorNumber in floors)
        {
            TepFloorContour contour = context.Geometry.GetContour(floorNumber);
            TepFloorHeight height = TepFloorHeights.Resolve(context, floorNumber);
            if (!contour.HasValue || height.HeightMeters is null)
            {
                missing.Add(FloorNumberParser.Format(floorNumber));
                continue;
            }

            sum += contour.PerimeterMeters * height.HeightMeters.Value;
            demonstrable.Add(floorNumber);
        }

        if (sum <= 0 && missing.Count == floors.Count)
        {
            return TepMethodResult.NoData(
                "Не удалось посчитать ни одного этажа: нужны и контур ГНС, и высота этажа.", section);
        }

        TepTrace trace = TepTrace.FromSections(
            section,
            TepContourSupport.FormulaSection(
                "Формула",
                "Σ по этажам > 0 (периметр ГНС этажа × высота этажа)",
                ("Площадь поверхности", TepValueText.Number(sum) + " " + TepUnitText.Short(TepUnit.SquareMeter)),
                ("Этажи без контура/высоты", missing.Count == 0 ? "нет" : string.Join(", ", missing)),
                ("Кукушки", "не учитываются (не моделируются)"),
                ("Подшивные потолки", "учитываются по методике")));

        if (missing.Count > 0)
        {
            return TepMethodResult.Warning(
                    sum, "Часть этажей пропущена (нет контура или высоты): " + string.Join(", ", missing) + ".", trace)
                .WithDemonstrableFloors(demonstrable);
        }

        return TepMethodResult.Calculated(sum, trace).WithDemonstrableFloors(demonstrable);
    }
}

/// <summary>
///     Строительный объём части здания: сумма по этажам (площадь ГНС × высота этажа).
/// </summary>
public sealed class VolumeMethod : ITepPositionMethod
{
    private readonly bool _aboveGround;

    /// <summary>Создаёт метод объёма.</summary>
    public VolumeMethod(bool aboveGround)
    {
        _aboveGround = aboveGround;
    }

    /// <inheritdoc />
    public string Id => _aboveGround ? TepPositionCatalog.MethodIds.VolumeAbove : TepPositionCatalog.MethodIds.VolumeUnderground;

    /// <inheritdoc />
    public string PositionId => _aboveGround ? "volume-above-ground" : "volume-underground";

    /// <inheritdoc />
    public string DisplayName => _aboveGround
        ? "Σ (площадь ГНС этажа × высота этажа), надземная часть"
        : "Σ (площадь ГНС этажа × высота этажа), подземная часть";

    /// <inheritdoc />
    public string Description => _aboveGround
        ? "Объём надземной части обобщённо по ГНС: от +0,000 до верхней отметки этажей НЧ."
        : "Объём подземной части обобщённо по ГНС: до +0,000 (верх ж/б перекрытия над -1 этажом).";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        IReadOnlyList<int> floors = _aboveGround ? TepContourSupport.FloorsAbove(context) : TepContourSupport.FloorsUnderground(context);
        TepTraceSection section = TepContourSupport.FloorsSection(context, floors, includeHeights: true);
        if (floors.Count == 0)
        {
            return TepMethodResult.NoData(
                _aboveGround ? "В модели нет надземных этажей." : "В модели нет подземных этажей.", section);
        }

        double sum = 0;
        var missing = new List<string>();
        var demonstrable = new List<int>();
        foreach (int floorNumber in floors)
        {
            TepFloorContour contour = context.Geometry.GetContour(floorNumber);
            TepFloorHeight height = TepFloorHeights.Resolve(context, floorNumber);
            if (!contour.HasValue || height.HeightMeters is null)
            {
                missing.Add(FloorNumberParser.Format(floorNumber));
                continue;
            }

            sum += contour.AreaSquareMeters * height.HeightMeters.Value;
            demonstrable.Add(floorNumber);
        }

        if (sum <= 0 && missing.Count == floors.Count)
        {
            return TepMethodResult.NoData(
                "Не удалось посчитать ни одного этажа: нужны и контур ГНС, и высота этажа.", section);
        }

        TepTrace trace = TepTrace.FromSections(
            section,
            TepContourSupport.FormulaSection(
                "Формула",
                _aboveGround
                    ? "Σ по этажам > 0 (площадь ГНС × высота этажа)"
                    : "Σ по этажам < 0 (площадь ГНС × высота этажа)",
                ("Объём", TepValueText.Number(sum) + " " + TepUnitText.Short(TepUnit.CubicMeter)),
                ("Этажи без контура/высоты", missing.Count == 0 ? "нет" : string.Join(", ", missing)),
                ("Граница НЧ/ПЧ", _aboveGround ? "низ — +0,000 (верх перекрытия над -1 эт.)" : "верх — +0,000 (верх перекрытия над -1 эт.)"),
                ("Кукушки", "не моделируются/не учитываются")));

        if (missing.Count > 0)
        {
            return TepMethodResult.Warning(
                    sum, "Часть этажей пропущена (нет контура или высоты): " + string.Join(", ", missing) + ".", trace)
                .WithDemonstrableFloors(demonstrable);
        }

        return TepMethodResult.Calculated(sum, trace).WithDemonstrableFloors(demonstrable);
    }
}
