namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Пересчёт единиц Revit в единицы ТЭП. Revit хранит длины в футах, а технико-экономические
///     показатели считаются и показываются в метрах, поэтому весь Revit-слой снимка пересчитывает
///     длины, площади и объёмы только здесь — политика единиц живёт в одном месте.
/// </summary>
internal static class TepUnits
{
    /// <summary>Футы → метры (длина, отметки).</summary>
    public static double ToMeters(double feet) => feet.ToMeters();

    /// <summary>Квадратные футы → квадратные метры (площадь).</summary>
    public static double ToSquareMeters(double squareFeet) =>
        UnitUtils.ConvertFromInternalUnits(squareFeet, UnitTypeId.SquareMeters);

    /// <summary>Кубические футы → кубические метры (объём).</summary>
    public static double ToCubicMeters(double cubicFeet) =>
        UnitUtils.ConvertFromInternalUnits(cubicFeet, UnitTypeId.CubicMeters);
}
