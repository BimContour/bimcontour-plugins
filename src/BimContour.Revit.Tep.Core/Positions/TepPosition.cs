using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;

namespace BimContour.Revit.Tep.Core.Positions;

/// <summary>
///     Позиция ТЭП из «ТЭП.xlsx» — одна строка итоговой таблицы показателей.
/// </summary>
/// <remarks>
///     Позиция — это требование к результату (наименование, единица измерения, порядок), а не способ расчёта:
///     способов у одной позиции может быть несколько (см. <see cref="MethodIds" />; например, у периметров
///     НЧ/ПЧ и объёмов — по плитам КР и альтернативный контурный по ГНС). Первый метод в <see cref="MethodIds" />
///     — по умолчанию; пользователь выбирает метод в окне плагина (вкладка «Позиции»), выбор хранится в
///     настройках расчета. MVP-методы перечислены в <see cref="TepPositionCatalog" />.
/// </remarks>
public sealed class TepPosition
{
    /// <summary>
    ///     Создаёт описание позиции.
    /// </summary>
    /// <param name="id">Стабильный идентификатор (латиница, kebab-case), не зависящий от названия.</param>
    /// <param name="order">Порядок вывода в таблице (1..N).</param>
    /// <param name="title">Наименование позиции в терминах пользователя.</param>
    /// <param name="unit">Единица измерения значения.</param>
    /// <param name="group">Группа позиций для читаемости таблицы.</param>
    /// <param name="methodIds">Идентификаторы методов расчёта в порядке предпочтения; первый — по умолчанию.</param>
    /// <param name="hint">Короткое пояснение методики (одна строка).</param>
    public TepPosition(
        string id,
        int order,
        string title,
        TepUnit unit,
        string group,
        IReadOnlyList<string> methodIds,
        string hint)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Позиция без идентификатора.", nameof(id));
        if (methodIds is null || methodIds.Count == 0) throw new ArgumentException("У позиции должен быть хотя бы один метод.", nameof(methodIds));

        Id = id;
        Order = order;
        Title = title;
        Unit = unit;
        Group = group;
        MethodIds = methodIds;
        Hint = hint;
    }

    /// <summary>Стабильный идентификатор позиции.</summary>
    public string Id { get; }

    /// <summary>Порядок вывода (1..N).</summary>
    public int Order { get; }

    /// <summary>Наименование позиции.</summary>
    public string Title { get; }

    /// <summary>Единица измерения значения.</summary>
    public TepUnit Unit { get; }

    /// <summary>Группа позиций (площади, периметры, этажи и т. п.).</summary>
    public string Group { get; }

    /// <summary>Методы расчёта в порядке предпочтения; первый — метод по умолчанию.</summary>
    public IReadOnlyList<string> MethodIds { get; }

    /// <summary>Короткое пояснение методики для окна плагина.</summary>
    public string Hint { get; }

    /// <summary>Метод по умолчанию.</summary>
    public string DefaultMethodId => MethodIds[0];

    /// <inheritdoc />
    public override string ToString() => $"{Order}. {Title} ({Unit})";

    /// <inheritdoc />
    public bool Equals(TepPosition? other) => other is not null && string.Equals(Id, other.Id, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as TepPosition);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);
}

/// <summary>
///     Каталог позиций ТЭП: позиции, которые можно получить из модели, без показателей,
///     требующих чтения документации (площадь участка по ГПЗУ, периметр ГПЗУ, машиноместа
///     надземной парковки).
/// </summary>
public static class TepPositionCatalog
{
    /// <summary>Идентификаторы методов MVP (по одному на позицию).</summary>
    public static class MethodIds
    {
        public const string FootprintAreaPlinth = "area-footprint-plinth";
        public const string FootprintAreaUnderground = "area-underground-level";
        public const string FoundationSlabArea = "foundation-slab-area";
        public const string FloorAreaAbove = "floor-area-above";
        public const string FloorAreaUnderground = "floor-area-underground";
        public const string FootprintPerimeterAbove = "perimeter-plinth";
        public const string PlinthPerimeterSlabWall = "perimeter-plinth-slab-wall";
        public const string PlinthPerimeterOwnSlab = "perimeter-plinth-own-slab";
        public const string FootprintPerimeterUnderground = "perimeter-underground";
        public const string UndergroundPerimeterSlabWall = "perimeter-underground-slab-wall";
        public const string FloorCountAbove = "floor-count-above";
        public const string FloorCountUnderground = "floor-count-underground";
        public const string HeightAboveGroundPart = "height-above-ground-part";
        public const string HeightUndergroundPart = "height-underground-part";
        public const string SurfaceAreaAbove = "surface-area-above";
        public const string SurfaceAreaSlabWalls = "surface-area-slab-walls";
        public const string VolumeAbove = "volume-above";
        public const string VolumeUnderground = "volume-underground";
        public const string VolumeAboveSlabFloors = "volume-above-slab-floors";
        public const string VolumeUndergroundSlabFloors = "volume-underground-slab-floors";
        public const string ParkingFloorMinus1 = "parking-floor-minus1";
        public const string ParkingFloorMinus2 = "parking-floor-minus2";
        public const string ParkingFloorMinus3 = "parking-floor-minus3";
        public const string TypicalFloorHeight = "typical-floor-height";
        public const string FloorHeight = "floor-height";
    }

    private static readonly TepPosition[] Items =
    {
        // Площади. MVP: только простые (подсчёт этажей); площади по ГНС — в следующих итерациях.
        new("area-building-footprint", 1, "Площадь застройки (по ГНС фасад в уровне цоколя)", TepUnit.SquareMeter,
            "Площади", new[] { MethodIds.FootprintAreaPlinth },
            "Контур наружных стен в уровне цоколя (ГНС), из активного документа и загруженных связей."),
        new("area-underground-level", 2, "Площадь подземной части (по ГНС (монолит) в уровне ПЧ)", TepUnit.SquareMeter,
            "Площади", new[] { MethodIds.FootprintAreaUnderground },
            "Площадь плиты перекрытия КР (плита этажа) в уровне ПЧ; стены в площадь не входят."),
        new("area-foundation-slab", 3, "Площадь фундаментной плиты, по которой распределены сваи", TepUnit.SquareMeter,
            "Площади", new[] { MethodIds.FoundationSlabArea },
            "Сумма площадей элементов, у типа которых «Код по классификатору» = 08.01.01."),
        new("area-above-ground", 4, "Площадь надземной части (суммарная ГНС по этажам)", TepUnit.SquareMeter,
            "Площади", new[] { MethodIds.FloorAreaAbove },
            "Сумма площадей перекрытий (плит этажей) надземной части; стены в площадь не входят."),
        new("area-underground", 5, "Площадь подземной части (суммарная ГНС по этажам)", TepUnit.SquareMeter,
            "Площади", new[] { MethodIds.FloorAreaUnderground },
            "Сумма площадей перекрытий (плит этажей) подземной части; стены в площадь не входят."),
        // Периметры.
        new("perimeter-above-ground", 6, "Периметры НЧ (по ГНС (фасад) в уровне цоколя)", TepUnit.Meter,
            "Периметры", new[] { MethodIds.PlinthPerimeterSlabWall, MethodIds.PlinthPerimeterOwnSlab, MethodIds.FootprintPerimeterAbove },
            "Длина стены, построенной по внешнему контуру плиты КР над цоколем (2-го этажа): её линия совпадает с наружным рядом несущих колонн, поэтому это ГНС в уровне цоколя."),
        new("perimeter-underground", 7, "Периметры ПЧ (по ГНС (монолит) в уровне ПЧ)", TepUnit.Meter,
            "Периметры", new[] { MethodIds.UndergroundPerimeterSlabWall, MethodIds.FootprintPerimeterUnderground },
            "Длина стены, построенной по внешнему контуру плиты КР уровня ПЧ (код 08.01.07), — она равна периметру ПЧ."),
        // Этажи.
        new("floor-count-above", 8, "Кол-во надземных этажей", TepUnit.Piece,
            "Этажи", new[] { MethodIds.FloorCountAbove },
            "Количество уникальных значений Demo_Номер этажа больше нуля."),
        new("floor-count-underground", 9, "Кол-во подземных этажей", TepUnit.Piece,
            "Этажи", new[] { MethodIds.FloorCountUnderground },
            "Количество уникальных значений Demo_Номер этажа меньше нуля."),
        // Высоты частей.
        new("height-above-ground-part", 10, "Высота НЧ (от ч.п. 1-го этажа (+0,000) до верхней отметки монолита)", TepUnit.Meter,
            "Высоты", new[] { MethodIds.HeightAboveGroundPart },
            "От 0,000 до максимальной верхней отметки ж/б конструкций надземной части."),
        new("height-underground-part", 11, "Высота ПЧ (от отметки низа ФП до ч.п. 1-го этажа (+0,000))", TepUnit.Meter,
            "Высоты", new[] { MethodIds.HeightUndergroundPart },
            "От низа фундаментной плиты (код 08.01.01) до 0,000."),
        // Поверхности и объёмы.
        new("surface-area-above", 12, "Площади поверхности зданий (выше 0)", TepUnit.SquareMeter,
            "Поверхности и объёмы", new[] { MethodIds.SurfaceAreaSlabWalls, MethodIds.SurfaceAreaAbove },
            "Σ по этажам выше 0: длина стены по плите КР этажа × (отметка следующего уровня − отметка этажа); кукушки не учитываются, подшивные потолки учитываются."),
        new("volume-above-ground", 13, "Строительный объём НЧ (обощённо по ГНС, кукушки не моделируются; граница по низу/верху ж/б перекрытия над -1 эт)", TepUnit.CubicMeter,
            "Поверхности и объёмы", new[] { MethodIds.VolumeAboveSlabFloors, MethodIds.VolumeAbove },
            "Σ по этажам выше 0: площадь плиты перекрытия КР по внешнему контуру (без отверстий и вырезов) × высота этажа; по каждому этажу строится проверочный элемент-объём."),
        new("volume-underground", 14, "Строительный объём ПЧ (обощённо по ГНС; граница по верху ж/б перекрытия над -1 эт)", TepUnit.CubicMeter,
            "Поверхности и объёмы", new[] { MethodIds.VolumeUndergroundSlabFloors, MethodIds.VolumeUnderground },
            "Площадь фундаментного перекрытия (плита нижнего подземного этажа, код 08.01.01) по внешнему контуру (без отверстий и вырезов) × сумма высот подземных этажей; по каждому этажу строится проверочный элемент-объём."),
        // Машиноместа.
        new("parking-minus1", 15, "Количество машиномест -1 этаж", TepUnit.Piece,
            "Машиноместа", new[] { MethodIds.ParkingFloorMinus1 },
            "Количество экземпляров категории «Парковка» (одно машиноместо) с Demo_Номер этажа = -1; надземные места в позиции не входят."),
        new("parking-minus2", 16, "Количество машиномест -2 этаж", TepUnit.Piece,
            "Машиноместа", new[] { MethodIds.ParkingFloorMinus2 },
            "Количество экземпляров категории «Парковка» (одно машиноместо) с Demo_Номер этажа = -2; надземные места в позиции не входят."),
        new("parking-minus3", 17, "Количество машиномест -3 этаж", TepUnit.Piece,
            "Машиноместа", new[] { MethodIds.ParkingFloorMinus3 },
            "Количество экземпляров категории «Парковка» (одно машиноместо) с Demo_Номер этажа = -3."),
        // Типовой этаж.
        new("typical-floor-height", 18, "Высота типового этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.TypicalFloorHeight },
            "Самая частая высота надземных этажей (по перекрытиям КР), начиная с первого типового."),
        // Высоты этажей.
        new("floor-height-6", 19, "Высота 6 этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.FloorHeight },
            "Низ перекрытия КР этажа 7 − верх перекрытия КР этажа 6 − 0,150 м."),
        new("floor-height-5", 20, "Высота 5 этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.FloorHeight },
            "Низ перекрытия КР этажа 6 − верх перекрытия КР этажа 5 − 0,150 м."),
        new("floor-height-4", 21, "Высота 4 этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.FloorHeight },
            "Низ перекрытия КР этажа 5 − верх перекрытия КР этажа 4 − 0,150 м."),
        new("floor-height-3", 22, "Высота 3 этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.FloorHeight },
            "Низ перекрытия КР этажа 4 − верх перекрытия КР этажа 3 − 0,150 м."),
        new("floor-height-2", 23, "Высота 2 этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.FloorHeight },
            "Низ перекрытия КР этажа 3 − верх перекрытия КР этажа 2 − 0,150 м."),
        new("floor-height-1", 24, "Высота 1 этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.FloorHeight },
            "Низ перекрытия КР этажа 2 − верх перекрытия КР этажа 1 − 0,150 м."),
        new("floor-height-minus1", 25, "Высота -1 этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.FloorHeight },
            "Низ перекрытия КР этажа 1 − верх перекрытия КР этажа -1 − 0,150 м."),
        new("floor-height-minus2", 26, "Высота -2 этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.FloorHeight },
            "Низ перекрытия КР этажа -1 − верх перекрытия КР этажа -2 − 0,150 м."),
        new("floor-height-minus3", 27, "Высота -3 этажа", TepUnit.Meter,
            "Высоты", new[] { MethodIds.FloorHeight },
            "Низ перекрытия КР этажа -2 − верх перекрытия КР этажа -3 − 0,150 м."),
    };

    /// <summary>Все позиции в порядке вывода.</summary>
    public static IReadOnlyList<TepPosition> All => Items;

    /// <summary>Возвращает позицию по идентификатору или <see langword="null" />.</summary>
    public static TepPosition? Find(string id) => Items.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal));

    /// <summary>Возвращает позиции, у которых есть метод указанного идентификатора.</summary>
    public static IEnumerable<TepPosition> ByMethod(string methodId) =>
        Items.Where(p => p.MethodIds.Contains(methodId, StringComparer.Ordinal));

    /// <summary>
    ///     Номер этажа, к которому относится позиция «Высота N этажа», либо <see langword="null" /> для
    ///     других позиций.
    /// </summary>
    public static int? GetFloorNumberOfHeightPosition(string positionId)
    {
        const string prefix = "floor-height-";
        if (!positionId.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string tail = positionId.Substring(prefix.Length).Replace("minus", "-");
        return int.TryParse(tail, out int number) ? number : null;
    }

    /// <summary>
    ///     Номер этажа, к которому относится позиция «Количество машиномест N этаж», либо <see langword="null" />.
    /// </summary>
    public static int? GetParkingFloor(string positionId)
    {
        const string prefix = "parking-minus";
        if (!positionId.StartsWith(prefix, StringComparison.Ordinal)) return null;
        return int.TryParse("-" + positionId.Substring(prefix.Length), out int number) ? number : null;
    }
}
