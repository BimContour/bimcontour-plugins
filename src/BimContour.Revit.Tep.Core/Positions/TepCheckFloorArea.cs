using System;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Geometry;

namespace BimContour.Revit.Tep.Core.Positions;

/// <summary>
///     Проверочная площадь этажа, которую строит Revit-слой: контур этажа, код позиции, для которой она
///     построена, и расчётная величина, записываемая на элемент. Один контур может строиться для разных
///     позиций с разными величинами (площадь контура, площадь × высота этажа, периметр × высота) —
///     поэтому код и величина передаются вместе с контуром, а не берутся из него.
/// </summary>
public sealed class TepCheckFloorArea
{
    /// <summary>
    ///     Создаёт проверочную площадь этажа.
    /// </summary>
    /// <param name="contour">Контур этажа, по которому строится проверочная площадь.</param>
    /// <param name="code">Код проверочного элемента позиции, для которой строится площадь.</param>
    /// <param name="value">Расчётная величина позиции, записываемая на элемент (в единицах <see cref="Unit" />).</param>
    /// <exception cref="ArgumentNullException"><paramref name="contour" /> или <paramref name="code" /> — <see langword="null" />.</exception>
    public TepCheckFloorArea(TepFloorContour contour, TepCheckElementCode code, double value)
    {
        Contour = contour ?? throw new ArgumentNullException(nameof(contour));
        Code = code ?? throw new ArgumentNullException(nameof(code));
        Value = value;
    }

    /// <summary>Контур этажа, по которому строится проверочная площадь.</summary>
    public TepFloorContour Contour { get; }

    /// <summary>Код проверочного элемента позиции, для которой строится площадь.</summary>
    public TepCheckElementCode Code { get; }

    /// <summary>Расчётная величина позиции, записываемая на элемент.</summary>
    public double Value { get; }

    /// <summary>Единица измерения расчётной величины.</summary>
    public TepUnit Unit => Code.Unit;

    /// <summary>Номер этажа проверочной площади.</summary>
    public int FloorNumber => Contour.FloorNumber;

    /// <summary>Площадь построена для подземного этажа.</summary>
    public bool IsUnderground => Contour.FloorNumber < 0;

    /// <summary>Описание проверочного элемента для параметра «Demo_Описание».</summary>
    public string Description => Code.Description;
}
