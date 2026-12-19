using System;
using System.Collections.Generic;
using System.Globalization;
using BimContour.Revit.Tep.Core.Calculation;

namespace BimContour.Revit.Tep.Core.Positions;

/// <summary>
///     Код проверочного элемента ТЭП: «777.&lt;номер позиции&gt;» (например, «777.13»). Один код —
///     одна позиция каталога: проверочные элементы, построенные для позиции, получают её код в параметр
///     типа «Код по классификатору», а по коду определяется имя типа («ТЭП 777.13»), описание для
///     параметра экземпляра «Demo_Описание» и единица измерения расчётной величины.
/// </summary>
public sealed class TepCheckElementCode
{
    /// <summary>
    ///     Создаёт код проверочного элемента.
    /// </summary>
    /// <param name="positionId">Идентификатор позиции каталога ТЭП (см. <see cref="TepPositionCatalog" />).</param>
    /// <param name="order">Номер позиции в каталоге (1..N) — из него строится код «777.NN».</param>
    /// <param name="title">Короткое название позиции для описания проверочного элемента.</param>
    /// <param name="unit">Единица измерения расчётной величины, записываемой на проверочный элемент.</param>
    /// <exception cref="ArgumentException">
    ///     <paramref name="positionId" /> или <paramref name="title" /> пусты.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="order" /> не положительный.</exception>
    public TepCheckElementCode(string positionId, int order, string title, TepUnit unit)
    {
        if (string.IsNullOrWhiteSpace(positionId)) throw new ArgumentException("Код проверочного элемента без позиции.", nameof(positionId));
        if (order <= 0) throw new ArgumentOutOfRangeException(nameof(order), "Номер позиции должен быть положительным.");
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Код проверочного элемента без названия.", nameof(title));

        PositionId = positionId;
        Order = order;
        Title = title;
        Unit = unit;
        Code = TepCheckElementCatalog.CodePrefix + order.ToString("D2", CultureInfo.InvariantCulture);
        TypeName = TepCheckElementCatalog.TypeNamePrefix + Code;
        Description = TepCheckElementCatalog.DescriptionPrefix + title + " (" + Code + ")";
    }

    /// <summary>Идентификатор позиции каталога ТЭП.</summary>
    public string PositionId { get; }

    /// <summary>Номер позиции в каталоге ТЭП.</summary>
    public int Order { get; }

    /// <summary>Короткое название позиции («строительный объём НЧ»).</summary>
    public string Title { get; }

    /// <summary>Единица измерения расчётной величины: м², м³ или м.</summary>
    public TepUnit Unit { get; }

    /// <summary>Код по классификатору, записываемый в параметр типа: «777.NN».</summary>
    public string Code { get; }

    /// <summary>Имя типа проверочных элементов этой позиции: «ТЭП 777.NN».</summary>
    public string TypeName { get; }

    /// <summary>Описание для параметра экземпляра «Demo_Описание»: «ТЭП: &lt;название&gt; (&lt;код&gt;)».</summary>
    public string Description { get; }

    /// <inheritdoc />
    public override string ToString() => TypeName + " — " + Description;
}

/// <summary>
///     Каталог кодов проверочных элементов ТЭП «777.&lt;номер позиции&gt;»: одна позиция — один код.
///     Код пишется в параметр ТИПА «Код по классификатору», тип создаётся отдельный на каждый код
///     (имя «ТЭП 777.NN»), а расчётная величина позиции пишется на элемент числом — в параметр,
///     который экспортируется в Power BI.
/// </summary>
/// <remarks>
///     Позиции без проверочной геометрии (количество этажей, высоты, машиноместа) кодов не имеют:
///     строить в модели нечего. Коды с пропусками (01–07, затем 12–14) повторяют номера позиций
///     каталога, чтобы код в модели читался как номер строки ТЭП.
/// </remarks>
public static class TepCheckElementCatalog
{
    /// <summary>Префикс кода проверочного элемента.</summary>
    public const string CodePrefix = "777.";

    /// <summary>Префикс имени типа проверочного элемента.</summary>
    public const string TypeNamePrefix = "ТЭП ";

    /// <summary>Префикс описания проверочного элемента.</summary>
    public const string DescriptionPrefix = "ТЭП: ";

    /// <summary>
    ///     Имя типа проверочных элементов прежних версий плагина (без кода): такие типы распознаются
    ///     как «свои» и удаляются, когда на них не остаётся элементов.
    /// </summary>
    public const string LegacyTypeName = "ТЭП";

    /// <summary>Код по классификатору прежних версий плагина (на типе «ТЭП»).</summary>
    public const string LegacyClassifierCode = "999";

    private static readonly TepCheckElementCode[] Items =
    {
        new("area-building-footprint", 1, "площадь застройки", TepUnit.SquareMeter),
        new("area-underground-level", 2, "площадь подземной части в уровне ПЧ", TepUnit.SquareMeter),
        new("area-foundation-slab", 3, "площадь фундаментной плиты", TepUnit.SquareMeter),
        new("area-above-ground", 4, "площадь надземной части", TepUnit.SquareMeter),
        new("area-underground", 5, "площадь подземной части", TepUnit.SquareMeter),
        new("perimeter-above-ground", 6, "периметр НЧ", TepUnit.Meter),
        new("perimeter-underground", 7, "периметр ПЧ", TepUnit.Meter),
        new("surface-area-above", 12, "площади поверхности", TepUnit.SquareMeter),
        new("volume-above-ground", 13, "строительный объём НЧ", TepUnit.CubicMeter),
        new("volume-underground", 14, "строительный объём ПЧ", TepUnit.CubicMeter)
    };

    /// <summary>Все коды проверочных элементов в порядке позиций каталога.</summary>
    public static IReadOnlyList<TepCheckElementCode> All => Items;

    /// <summary>Код проверочного элемента по коду классификатора («777.13»); нет кода — <see langword="null" />.</summary>
    /// <param name="code">Код по классификатору.</param>
    public static TepCheckElementCode? FindByCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;

        string value = code!.Trim();
        foreach (TepCheckElementCode item in Items)
        {
            if (string.Equals(item.Code, value, StringComparison.Ordinal)) return item;
        }

        return null;
    }

    /// <summary>Код проверочного элемента по идентификатору позиции каталога ТЭП; нет кода — <see langword="null" />.</summary>
    /// <param name="positionId">Идентификатор позиции каталога ТЭП.</param>
    public static TepCheckElementCode? FindByPosition(string? positionId)
    {
        if (string.IsNullOrWhiteSpace(positionId)) return null;

        string value = positionId!.Trim();
        foreach (TepCheckElementCode item in Items)
        {
            if (string.Equals(item.PositionId, value, StringComparison.Ordinal)) return item;
        }

        return null;
    }

    /// <summary>
    ///     Код проверочного элемента по идентификатору позиции; для позиции без кода — исключение.
    ///     Используется там, где код обязателен (построение проверочных элементов позиции).
    /// </summary>
    /// <param name="positionId">Идентификатор позиции каталога ТЭП.</param>
    /// <exception cref="InvalidOperationException">У позиции нет кода проверочного элемента.</exception>
    public static TepCheckElementCode Required(string positionId) =>
        FindByPosition(positionId)
        ?? throw new InvalidOperationException("У позиции «" + positionId + "» нет кода проверочного элемента.");

    /// <summary>
    ///     Тип проверочного элемента создан плагином: имя «ТЭП» (прежнее) или «ТЭП 777.NN».
    /// </summary>
    /// <param name="typeName">Имя типа элемента Revit.</param>
    public static bool IsPluginTypeName(string? typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName)) return false;

        string value = typeName!.Trim();
        return string.Equals(value, LegacyTypeName, StringComparison.Ordinal)
               || value.StartsWith(TypeNamePrefix, StringComparison.Ordinal);
    }
}
