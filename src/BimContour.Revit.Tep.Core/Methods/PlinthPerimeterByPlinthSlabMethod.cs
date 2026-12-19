using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Периметр НЧ по внешнему контуру плиты КР <b>самого цоколя</b> (1-го этажа): по её внешнему контуру
///     Revit-слой строит тонкую стену высотой этажа, а значение позиции — суммарная длина этой стены.
/// </summary>
/// <remarks>
///     Альтернативный метод позиции 6 для моделей, где контур плиты 1-го этажа и есть линия фасада.
///     По умолчанию периметр НЧ считается по плите перекрытия над цоколем
///     (<see cref="PlinthPerimeterBySlabWallMethod" />): вырезы плиты 1-го этажа под проезды и входные
///     группы делают её контур «ломаным» и не совпадают с линией наружных стен.
///     Измерение плиты 1-го этажа кладёт в снимок Revit-слой (<see cref="TepModelSnapshot.PlinthPerimeter" />).
/// </remarks>
public sealed class PlinthPerimeterByPlinthSlabMethod : ITepPositionMethod
{
    /// <inheritdoc />
    public string Id => TepPositionCatalog.MethodIds.PlinthPerimeterOwnSlab;

    /// <inheritdoc />
    public string PositionId => "perimeter-above-ground";

    /// <inheritdoc />
    public string DisplayName => "Длина стены по внешнему контуру плиты КР 1 этажа";

    /// <inheritdoc />
    public string Description =>
        "По внешнему контуру плиты КР 1-го этажа (код 08.01.07) строится стена толщиной 1 мм и высотой этажа "
        + "(расстояние до следующего уровня); периметр — суммарная длина этой стены. Метод подходит, когда контур "
        + "плиты 1-го этажа совпадает с линией фасада; вырезы плиты под проезды и входные группы его увеличивают.";

    /// <inheritdoc />
    public TepMethodResult Calculate(TepCalculationContext context)
    {
        TepPlinthPerimeterMeasure? measure = TepPlinthPerimeterPicker.SelectPlinthSlab(context.Snapshot.SlabPerimeters)
                                           ?? context.Snapshot.PlinthPerimeter;
        if (measure is not null && measure.HasValue) return CalculateByMeasure(context, measure);

        // Плита 1-го этажа не найдена или стена по её контуру не построена — прежний контурный расчёт
        // ГНС со статусом «Предупреждение».
        TepMethodResult fallback = TepContourSupport.CalculatePlinthContourPerimeter(context);
        const string fallbackNote =
            "Плита КР 1-го этажа не найдена или стена по её контуру не построена — периметр взят по контуру ГНС (альтернативный расчёт).";
        if (fallback.Value is double fallbackValue)
        {
            string note = fallback.Note is null ? fallbackNote : fallback.Note + " " + fallbackNote;
            return TepMethodResult.Warning(fallbackValue, note, fallback.Trace)
                .WithDemonstrableFloors(fallback.DemonstrableFloors);
        }

        string noDataNote = fallback.Note is null ? fallbackNote : fallback.Note + " " + fallbackNote;
        return TepMethodResult.NoData(noDataNote, fallback.Trace);
    }

    /// <summary>Результат по измерению Revit-слоя: плита 1-го этажа и суммарная длина построенных стен.</summary>
    private static TepMethodResult CalculateByMeasure(TepCalculationContext context, TepPlinthPerimeterMeasure measure)
    {
        string plateRule = "плита КР 1-го этажа (этаж " + measure.FloorNumber
                           + ", код " + context.Settings.FloorSlabTypeCode + ")";
        return PlinthPerimeterMeasureResult.Create(
            context,
            measure,
            plateRule,
            "По внешнему контуру плиты КР 1-го этажа строится стена высотой этажа; периметр = её суммарная длина "
            + "(вырезы плиты под проезды и входные группы входят в контур).",
            null);
    }
}
