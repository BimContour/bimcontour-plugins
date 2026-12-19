using System.Collections.Generic;
using BimContour.Revit.Tep.Core.Calculation;

namespace BimContour.Revit.Tep.Core.Methods;

/// <summary>
///     Набор методов MVP: простые позиции, которые считаются по параметрам элементов и отметкам уровней.
///     Площади/периметры/объёмы по контуру ГНС и прочие геометрические позиции появятся следующими итерациями
///     как дополнительные методы тех же позиций (каталог это уже поддерживает).
/// </summary>
public static class MvpMethods
{
    private static readonly int[] HeightFloors = { 6, 5, 4, 3, 2, 1, -1, -2, -3 };
    private static readonly int[] ParkingFloors = { -1, -2, -3 };

    /// <summary>
    ///     Создаёт все методы MVP.
    /// </summary>
    public static IReadOnlyList<ITepPositionMethod> CreateAll()
    {
        var methods = new List<ITepPositionMethod>
        {
            new FloorCountMethod(aboveGround: true),
            new FloorCountMethod(aboveGround: false)
        };

        foreach (int floor in HeightFloors) methods.Add(new FloorHeightMethod(floor));
        foreach (int floor in ParkingFloors) methods.Add(new ParkingCountMethod(floor));
        methods.Add(new TypicalFloorHeightMethod());

        // Геометрия ГНС и производные площади/периметры/объёмы.
        methods.Add(new PlinthPerimeterBySlabWallMethod());
        methods.Add(new PlinthPerimeterByPlinthSlabMethod());
        methods.Add(new UndergroundPerimeterBySlabWallMethod());
        methods.Add(new PlinthAreaMethod());
        methods.Add(new UndergroundLevelAreaMethod());
        methods.Add(new FloorAreaSumMethod(aboveGround: true));
        methods.Add(new FloorAreaSumMethod(aboveGround: false));
        methods.Add(new FloorPerimeterMethod(aboveGround: true));
        methods.Add(new FloorPerimeterMethod(aboveGround: false));
        methods.Add(new SurfaceAreaBySlabWallsMethod());
        methods.Add(new SurfaceAreaAboveMethod());
        methods.Add(new VolumeBySlabFloorsMethod(aboveGround: true));
        methods.Add(new VolumeBySlabFloorsMethod(aboveGround: false));
        methods.Add(new VolumeMethod(aboveGround: true));
        methods.Add(new VolumeMethod(aboveGround: false));

        // Позиции по параметрам/кодам без контура.
        methods.Add(new FoundationSlabAreaMethod());
        methods.Add(new AboveGroundPartHeightMethod());
        methods.Add(new UndergroundPartHeightMethod());
        return methods;
    }
}
