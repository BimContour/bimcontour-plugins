using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Периметр НЧ по ГНС (фасад) в уровне цоколя — по плите перекрытия <b>над цоколем</b> (2-го этажа):
///     по её внешнему контуру Revit-слой строит тонкую стену высотой этажа, а значение позиции —
///     суммарная длина этой стены. Плита над цоколем повторяет линию наружного ряда несущих колонн,
///     поэтому её периметр и есть периметр НЧ (ГНС) в уровне цоколя: вырезы плиты 1-го этажа под
///     проезды и входные группы на значение не влияют.
/// </summary>
/// <remarks>
///     Измерение выполняет Revit-слой и кладёт в снимок модели список измерений по этажам
///     (<see cref="TepModelSnapshot.SlabPerimeters" />); выбор плиты — <see cref="TepPlinthPerimeterPicker" />.
///     Если плиты над цоколем нет, берётся плита самого цоколя (прежний расчёт), а если нет и её или
///     стену построить нельзя — прежний контурный расчёт ГНС со статусом «Предупреждение».
/// </remarks>
public sealed class PlinthPerimeterBySlabWallMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.PlinthPerimeterSlabWall;

    /// <inheritdoc />
    public string PositionId => "perimeter-above-ground";

    /// <inheritdoc />
    public string DisplayName => "Длина стены по контуру плиты перекрытия над цоколем (линия несущих колонн)";

    /// <inheritdoc />
    public string Description =>
        "По внешнему контуру плиты КР над цоколем (плита 2-го этажа, код 08.01.07) строится стена толщиной 1 мм "
        + "и высотой этажа; периметр НЧ — суммарная длина этой стены. Линия плиты над цоколем совпадает с наружным "
        + "рядом несущих колонн (ГНС в уровне цоколя), поэтому вырезы плиты 1-го этажа (проезды, входные группы) "
        + "на периметр не влияют.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        TepPlinthPerimeterMeasure? measure = TepPlinthPerimeterPicker.SelectFloorAbovePlinth(context.Snapshot.SlabPerimeters);
        if (measure is not null && measure.HasValue) return CalculateByMeasure(context, measure);

        // Плиты над цоколем нет (или стена по её контуру не построена, например документ открыт только
        // для чтения) — оставляем прежний контурный расчёт ГНС со статусом «Предупреждение»: проверяющий
        // должен видеть, что периметр взят не по плите.
        TepMethodResult fallback = TepContourSupport.CalculatePlinthContourPerimeter(context);
        const string fallbackNote =
            "Плита КР над цоколем не найдена или стена по её контуру не построена — периметр взят по контуру ГНС (альтернативный расчёт).";
        if (fallback.Value is double fallbackValue)
        {
            string note = fallback.Note is null ? fallbackNote : fallback.Note + " " + fallbackNote;
            return TepMethodResult.Warning(fallbackValue, note, fallback.Trace)
                .WithDemonstrableFloors(fallback.DemonstrableFloors);
        }

        string noDataNote = fallback.Note is null ? fallbackNote : fallback.Note + " " + fallbackNote;
        return TepMethodResult.NoData(noDataNote, fallback.Trace);
    }

    /// <summary>
    ///     Результат по измерению Revit-слоя: плита над цоколем, построенные по её контуру стены и
    ///     суммарная длина.
    /// </summary>
    private static TepMethodResult CalculateByMeasure(TepCalculationContext context, TepPlinthPerimeterMeasure measure)
    {
        string plateRule = "плита перекрытия над цоколем (этаж " + measure.FloorNumber
                           + ", код " + context.Settings.FloorSlabTypeCode + ") — по ней стоит наружный ряд несущих колонн";
        return PlinthPerimeterMeasureResult.Create(
            context,
            measure,
            plateRule,
            "Плита над цоколем повторяет линию наружного ряда несущих колонн; по её внешнему контуру строится "
            + "стена высотой этажа, периметр НЧ = её суммарная длина.",
            null);
    }
}
