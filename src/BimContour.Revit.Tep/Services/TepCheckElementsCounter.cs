using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.Tep.Core.Positions;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Количество проверочных элементов плагина в модели по коду позиции и категории: строка таблицы
///     «Элементы проверки» вкладки «Результаты» (например, «777.06», «Стены», 668).
/// </summary>
public sealed class TepCheckElementCount
{
    /// <summary>Создаёт запись «код позиции — категория — количество».</summary>
    /// <param name="code">Код проверочного элемента «777.NN»; <see langword="null" /> — старый элемент без кода.</param>
    /// <param name="categoryName">Категория Revit, в которой находятся элементы.</param>
    /// <param name="count">Сколько таких элементов в документе.</param>
    public TepCheckElementCount(string? code, string categoryName, int count)
    {
        Code = code;
        CategoryName = categoryName;
        Count = count;
    }

    /// <summary>Код проверочного элемента «777.NN»; <see langword="null" /> — проверочный элемент без кода.</summary>
    public string? Code { get; }

    /// <summary>Категория Revit проверочных элементов.</summary>
    public string CategoryName { get; }

    /// <summary>Количество элементов.</summary>
    public int Count { get; }
}

/// <summary>
///     Сколько проверочных элементов плагина сейчас в активном документе: всего и по кодам позиций.
///     Снимок сам эти элементы не видит (они исключаются из снимка), поэтому вкладка «Результаты»
///     показывает состояние модели отдельным подсчётом.
/// </summary>
public sealed class TepCheckElementsReport
{
    /// <summary>Создаёт отчёт подсчёта проверочных элементов.</summary>
    /// <param name="counts">Количество по кодам позиций и категориям; может быть пустым.</param>
    public TepCheckElementsReport(IReadOnlyList<TepCheckElementCount> counts)
    {
        Counts = counts ?? Array.Empty<TepCheckElementCount>();
        TotalCount = Counts.Sum(item => item.Count);
    }

    /// <summary>Количество проверочных элементов по кодам позиций и категориям.</summary>
    public IReadOnlyList<TepCheckElementCount> Counts { get; }

    /// <summary>Всего проверочных элементов плагина в документе.</summary>
    public int TotalCount { get; }

    /// <summary>Пустой отчёт: проверочных элементов в документе нет или подсчёт не удался.</summary>
    public static TepCheckElementsReport Empty { get; } = new(Array.Empty<TepCheckElementCount>());
}

/// <summary>
///     Считает проверочные элементы ТЭП в активном документе: и элементы на новых типах
///     «ТЭП 777.NN» (код позиции — из имени типа), и наследие — на прежнем типе «ТЭП»/«ТЭП_Периметр_НЧ»
///     или с маркером плагина в «Комментариях» (тогда код неизвестен). Работает на Revit-потоке, только
///     читает модель; ошибка чтения не роняет операцию — отчёт получается пустым/неполным.
/// </summary>
public sealed class TepCheckElementsCounter
{
    /// <summary>
    ///     Считает проверочные элементы плагина в документе.
    /// </summary>
    /// <param name="document">Активный документ.</param>
    /// <returns>Количество по кодам позиций и категориям, отсортированное по коду (наследие — в конце).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document" /> — <see langword="null" />.</exception>
    public TepCheckElementsReport Count(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        try
        {
            return CountCore(document);
        }
        catch (Exception)
        {
            return TepCheckElementsReport.Empty;
        }
    }

    private static TepCheckElementsReport CountCore(Document document)
    {
        Dictionary<long, TypeCheckInfo> pluginTypes = CollectPluginTypes(document);

        // Ключ — код позиции (null для наследия) и категория: одна строка таблицы «Результаты».
        var counts = new Dictionary<(string? Code, string Category), int>();
        foreach (Element element in new FilteredElementCollector(document).WhereElementIsNotElementType())
        {
            if (TryGetPluginType(element, pluginTypes, out TypeCheckInfo? type))
            {
                Add(counts, type!.Code, type.CategoryName);
                continue;
            }

            // Элементы, созданные плагином на «не своём» типе (тип создать не удалось) или прежним
            // типом «ТЭП_Периметр_НЧ»: их выдаёт маркер в «Комментариях». Комментарии читаются только
            // у тех классов, из которых плагин строит проверочную геометрию, — прочие элементы модели
            // не трогаем.
            if (!IsMarkerCandidate(element)) continue;
            if (!TepSnapshotBuilder.IsPluginDemoElement(element)) continue;

            Add(counts, code: null, CategoryNameOf(element));
        }

        List<TepCheckElementCount> result = counts
            .OrderBy(pair => pair.Key.Code is null ? 1 : 0)
            .ThenBy(pair => pair.Key.Code, StringComparer.Ordinal)
            .ThenBy(pair => pair.Key.Category, StringComparer.Ordinal)
            .Select(pair => new TepCheckElementCount(pair.Key.Code, pair.Key.Category, pair.Value))
            .ToList();
        return new TepCheckElementsReport(result);
    }

    /// <summary>
    ///     Типы проверочных элементов документа: имя типа распознаётся как «ТЭП 777.NN», «ТЭП» или
    ///     «ТЭП_Периметр_НЧ»; код берётся из имени типа, категория — у типа.
    /// </summary>
    private static Dictionary<long, TypeCheckInfo> CollectPluginTypes(Document document)
    {
        var types = new Dictionary<long, TypeCheckInfo>();
        foreach (ElementType type in new FilteredElementCollector(document).WhereElementIsElementType().Cast<ElementType>())
        {
            try
            {
                string? name = type.Name;
                if (!TepCheckElementCatalog.IsPluginTypeName(name)
                    && !string.Equals(name?.Trim(), TepDemoTypes.LegacyWallTypeName, StringComparison.Ordinal))
                {
                    continue;
                }

                types[type.Id.ToLong()] = new TypeCheckInfo(ResolveCode(name), CategoryNameOf(type));
            }
            catch (Exception)
            {
                // Тип без читаемого имени/категории не участвует: подсчёт — диагностика, а не расчёт.
            }
        }

        return types;
    }

    /// <summary>Тип элемента — проверочный тип плагина; <see langword="null" />-информация для прочих.</summary>
    private static bool TryGetPluginType(
        Element element,
        Dictionary<long, TypeCheckInfo> pluginTypes,
        out TypeCheckInfo? type)
    {
        type = null;
        try
        {
            ElementId typeId = element.GetTypeId();
            if (typeId is null || typeId == ElementId.InvalidElementId) return false;

            return pluginTypes.TryGetValue(typeId.ToLong(), out type);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Код проверочного элемента из имени типа: «ТЭП 777.13» → «777.13»; прежний тип «ТЭП» и
    ///     «ТЭП_Периметр_НЧ» кода не несут — <see langword="null" />.
    /// </summary>
    private static string? ResolveCode(string? typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName)) return null;

        string name = typeName!.Trim();
        if (name.Length <= TepCheckElementCatalog.TypeNamePrefix.Length
            || !name.StartsWith(TepCheckElementCatalog.TypeNamePrefix, StringComparison.Ordinal))
        {
            return null;
        }

        string code = name.Substring(TepCheckElementCatalog.TypeNamePrefix.Length).Trim();
        return TepCheckElementCatalog.FindByCode(code)?.Code;
    }

    /// <summary>
    ///     Из классов, которые строит плагин, стоит читать «Комментарии»: стены, проверочные площади и
    ///     объёмы (DirectShape), прежние проверочные перекрытия (Floor).
    /// </summary>
    private static bool IsMarkerCandidate(Element element) =>
        element is Wall || element is DirectShape || element is Floor;

    private static string CategoryNameOf(Element element)
    {
        try
        {
            return element.Category?.Name ?? "—";
        }
        catch (Exception)
        {
            return "—";
        }
    }

    private static void Add(Dictionary<(string? Code, string Category), int> counts, string? code, string category) =>
        counts[(code, category)] = counts.TryGetValue((code, category), out int count) ? count + 1 : 1;

    /// <summary>Данные проверочного типа: код позиции (null — без кода) и категория.</summary>
    private sealed class TypeCheckInfo
    {
        public TypeCheckInfo(string? code, string categoryName)
        {
            Code = code;
            CategoryName = categoryName;
        }

        public string? Code { get; }

        public string CategoryName { get; }
    }
}
