namespace BimContour.Revit.Tep.Core.Calculation;

/// <summary>
///     Единица измерения значения позиции ТЭП.
/// </summary>
public enum TepUnit
{
    /// <summary>Квадратные метры, м².</summary>
    SquareMeter = 0,

    /// <summary>Кубические метры, м³.</summary>
    CubicMeter = 1,

    /// <summary>Метры, м.</summary>
    Meter = 2,

    /// <summary>Штуки, шт.</summary>
    Piece = 3
}

/// <summary>
///     Текстовые обозначения единиц измерения.
/// </summary>
public static class TepUnitText
{
    /// <summary>Короткое обозначение единицы для таблицы: «м²», «м³», «м», «шт».</summary>
    public static string Short(TepUnit unit)
    {
        switch (unit)
        {
            case TepUnit.SquareMeter: return "м²";
            case TepUnit.CubicMeter: return "м³";
            case TepUnit.Meter: return "м";
            default: return "шт";
        }
    }
}
