using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Типы проверочных элементов ТЭП: на каждый код «777.NN» — свой тип с именем «ТЭП 777.NN» в своей
///     категории (стены — «Стены», проверочные площади и объёмы — «Обобщенные модели»), и в параметре
///     типа «Код по классификатору» (имя — из настроек) записан этот код. Так проверочные элементы
///     можно отфильтровать/скрыть/удалить по типу и коду позиции, не разбирая «Комментарии».
/// </summary>
/// <remarks>
///     Категория у элементов остаётся обычной, поэтому типов столько же, сколько кодов в категории.
///     Типы прежних версий плагина («ТЭП» с кодом 999 и «ТЭП_Периметр_НЧ») распознаются как «свои»:
///     на них элементы больше не переводятся (нужен новый тип с кодом), а неиспользуемые типы
///     удаляются. Работает на Revit-потоке и внутри транзакции вызывающего: создание типа — изменение
///     модели. Если у типов категории параметр кода не привязан, плагин пытается привязать его к
///     категории (той же Definition из «Параметров проекта»); если привязать нельзя — тип создаётся
///     без кода, а причина попадает в предупреждения прогона.
/// </remarks>
public static class TepDemoTypes
{
    /// <summary>Имя типа стен периметра, который создавали прежние версии плагина.</summary>
    public const string LegacyWallTypeName = "ТЭП_Периметр_НЧ";

    /// <summary>Толщина стены периметра, мм: стена очень тонкая, чтобы её длина совпадала с периметром.</summary>
    public const double WallThicknessMillimeters = 1.0;

    private const double MetersPerFoot = 0.3048;
    private const double FeetPerMeter = 1.0 / MetersPerFoot;

    /// <summary>Тип стены проверочных стен позиции в документе, без создания.</summary>
    /// <param name="document">Активный документ.</param>
    /// <param name="typeName">Имя типа проверочных стен (например, «ТЭП 777.06»).</param>
    public static WallType? FindWallType(Document document, string typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName)) return null;

        try
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(WallType))
                .Cast<WallType>()
                .FirstOrDefault(type => string.Equals(type.Name, typeName, StringComparison.Ordinal));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Тип проверочных объёмов и площадей позиции (DirectShape) в документе, без создания.</summary>
    /// <param name="document">Активный документ.</param>
    /// <param name="typeName">Имя типа проверочных элементов (например, «ТЭП 777.13»).</param>
    public static DirectShapeType? FindVolumeType(Document document, string typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName)) return null;

        try
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(DirectShapeType))
                .Cast<DirectShapeType>()
                .FirstOrDefault(type => string.Equals(type.Name, typeName, StringComparison.Ordinal));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Тип стены проверочного элемента позиции: существующий или новый — тонкий (1 мм), созданный
    ///     дублированием самого тонкого базового типа стены. У типа записывается код позиции.
    /// </summary>
    /// <param name="document">Активный документ (внутри транзакции).</param>
    /// <param name="settings">Настройки расчёта: имя параметра кода классификатора.</param>
    /// <param name="code">Код проверочного элемента позиции (тип создаётся на каждый код).</param>
    /// <param name="messages">Предупреждения прогона: создание типа и проблемы с кодом.</param>
    public static WallType? GetOrCreateWallType(
        Document document,
        TepSettings settings,
        TepCheckElementCode code,
        List<string> messages)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (code is null) throw new ArgumentNullException(nameof(code));
        if (messages is null) throw new ArgumentNullException(nameof(messages));

        WallType? existing = FindWallType(document, code.TypeName);
        if (existing is not null)
        {
            ApplyClassifierCode(existing, settings, code, messages, "проверочных стен");
            return existing;
        }

        WallType? baseType = FindBaseWallType(document);
        if (baseType is null)
        {
            messages.Add("В документе нет типов стен — тип «" + code.TypeName + "» для проверочных стен не создать.");
            return null;
        }

        try
        {
            if (baseType.Duplicate(code.TypeName) is not WallType thin)
            {
                messages.Add("Не удалось создать тип стен «" + code.TypeName + "» дублированием «" + baseType.Name + "».");
                return null;
            }

            CompoundStructure? structure = thin.GetCompoundStructure();
            if (structure is not null && structure.LayerCount > 0)
            {
                structure.SetLayerWidth(0, WallThicknessMillimeters / 1000.0 * FeetPerMeter);
                thin.SetCompoundStructure(structure);
            }

            double widthMillimeters = thin.Width * MetersPerFoot * 1000.0;
            messages.Add("Создан тип проверочных стен «" + code.TypeName + "» (толщина "
                         + TepValueText.Number(widthMillimeters) + " мм).");
            ApplyClassifierCode(thin, settings, code, messages, "проверочных стен");
            messages.Add(DescribeClassifierCode(thin, settings, code, "проверочных стен"));
            return thin;
        }
        catch (Exception exception)
        {
            messages.Add("Не удалось создать тип стен «" + code.TypeName + "» («" + exception.Message
                         + "») — используется «" + baseType.Name + "».");
            return baseType;
        }
    }

    /// <summary>
    ///     Тип проверочных объёмов или площадей позиции в категории «Обобщенные модели»: существующий
    ///     или новый. У типа записывается код позиции (при необходимости параметр привязывается
    ///     к категории).
    /// </summary>
    /// <param name="document">Активный документ (внутри транзакции).</param>
    /// <param name="categoryId">Категория проверочных элементов (обычно «Обобщенные модели»).</param>
    /// <param name="settings">Настройки расчёта: имя параметра кода классификатора.</param>
    /// <param name="code">Код проверочного элемента позиции (тип создаётся на каждый код).</param>
    /// <param name="messages">Предупреждения прогона: создание типа и проблемы с кодом.</param>
    public static DirectShapeType? GetOrCreateVolumeType(
        Document document,
        ElementId categoryId,
        TepSettings settings,
        TepCheckElementCode code,
        List<string> messages)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (categoryId is null) throw new ArgumentNullException(nameof(categoryId));
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (code is null) throw new ArgumentNullException(nameof(code));
        if (messages is null) throw new ArgumentNullException(nameof(messages));

        DirectShapeType? existing = FindVolumeType(document, code.TypeName);
        if (existing is not null)
        {
            ApplyClassifierCode(existing, settings, code, messages, "проверочных объёмов");
            return existing;
        }

        try
        {
            DirectShapeType created = DirectShapeType.Create(document, code.TypeName, categoryId);
            messages.Add("Создан тип проверочных элементов «" + code.TypeName + "» («Обобщенные модели»).");
            ApplyClassifierCode(created, settings, code, messages, "проверочных объёмов");
            messages.Add(DescribeClassifierCode(created, settings, code, "проверочных объёмов"));
            return created;
        }
        catch (Exception exception)
        {
            messages.Add("Не удалось создать тип «" + code.TypeName + "» для проверочных элементов («"
                         + exception.Message + "») — элементы строятся без собственного типа.");
            return null;
        }
    }

    /// <summary>
    ///     Записывает в параметр типа «Код по классификатору» код проверочного элемента позиции.
    ///     Если параметр к категории не привязан — пытается привязать его (той же Definition из
    ///     «Параметров проекта»); если не получилось, причина попадает в предупреждения.
    /// </summary>
    /// <param name="type">Тип проверочных элементов.</param>
    /// <param name="settings">Настройки расчёта: имя параметра кода классификатора.</param>
    /// <param name="code">Код проверочного элемента позиции.</param>
    /// <param name="messages">Предупреждения прогона.</param>
    /// <param name="label">Название проверочных элементов для сообщений («проверочных стен» и т. п.).</param>
    public static void ApplyClassifierCode(
        ElementType type,
        TepSettings settings,
        TepCheckElementCode code,
        List<string> messages,
        string label)
    {
        if (type is null) throw new ArgumentNullException(nameof(type));
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (code is null) throw new ArgumentNullException(nameof(code));
        if (messages is null) throw new ArgumentNullException(nameof(messages));

        string parameterName = settings.TypeCodeParameterName;
        if (string.IsNullOrWhiteSpace(parameterName))
        {
            messages.Add("Не задано имя параметра кода по классификатору — тип «" + code.TypeName + "» без кода.");
            return;
        }

        Parameter? parameter = type.LookupParameter(parameterName);
        if (parameter is null)
        {
            if (TryBindTypeParameter(type, parameterName))
            {
                Element? refreshed = type.Document?.GetElement(type.Id);
                if (refreshed is ElementType refreshedType) parameter = refreshedType.LookupParameter(parameterName);
            }
        }

        if (parameter is null)
        {
            messages.Add("У типа «" + code.TypeName + "» (" + label + ") нет параметра «" + parameterName
                         + "» — код по классификатору " + code.Code + " не записан.");
            return;
        }

        try
        {
            if (parameter.IsReadOnly)
            {
                messages.Add("Параметр «" + parameterName + "» у типа «" + code.TypeName + "» (" + label
                             + ") только для чтения — код по классификатору " + code.Code + " не записан.");
                return;
            }

            if (parameter.StorageType == StorageType.String)
            {
                if (!string.Equals(parameter.AsString(), code.Code, StringComparison.Ordinal))
                    parameter.Set(code.Code);
            }
            else if (parameter.StorageType == StorageType.Integer
                     && int.TryParse(code.Code, out int integerCode)
                     && parameter.AsInteger() != integerCode)
            {
                parameter.Set(integerCode);
            }
            else
            {
                messages.Add("Параметр «" + parameterName + "» у типа «" + code.TypeName + "» (" + label
                             + ") не текстовый — код по классификатору " + code.Code + " не записан.");
            }
        }
        catch (Exception exception)
        {
            messages.Add("Не удалось записать код по классификатору " + code.Code + " у типа «"
                         + code.TypeName + "» (" + label + "): " + exception.Message);
        }
    }

    /// <summary>
    ///     Удаляет созданные плагином типы проверочных элементов, если элементов этих типов в документе
    ///     не осталось: и типы с кодами «ТЭП 777.NN», и наследие — «ТЭП» (код 999) и «ТЭП_Периметр_НЧ».
    /// </summary>
    /// <param name="document">Активный документ (внутри транзакции).</param>
    /// <param name="messages">Предупреждения прогона.</param>
    public static void DeleteUnusedTypes(Document document, List<string> messages)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (messages is null) throw new ArgumentNullException(nameof(messages));

        try
        {
            var usedTypeIds = new HashSet<long>();
            foreach (Element element in new FilteredElementCollector(document).WhereElementIsNotElementType())
            {
                ElementId typeId;
                try
                {
                    typeId = element.GetTypeId();
                }
                catch (Exception)
                {
                    continue;
                }

                if (typeId is not null && typeId != ElementId.InvalidElementId) usedTypeIds.Add(typeId.ToLong());
            }

            var unused = new List<ElementId>();
            var unusedNames = new List<string>();
            foreach (ElementType type in new FilteredElementCollector(document).WhereElementIsElementType().Cast<ElementType>())
            {
                string? name = type.Name;
                bool ours = TepCheckElementCatalog.IsPluginTypeName(name)
                            || string.Equals(name, LegacyWallTypeName, StringComparison.Ordinal);
                if (!ours || usedTypeIds.Contains(type.Id.ToLong())) continue;

                unused.Add(type.Id);
                if (!string.IsNullOrWhiteSpace(name)) unusedNames.Add(name!);
            }

            if (unused.Count == 0) return;

            document.Delete(unused);
            messages.Add("Удалены неиспользуемые проверочные типы: " + unused.Count + " ("
                         + string.Join(", ", unusedNames.Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal))
                         + ").");
        }
        catch (Exception)
        {
            // Удаление типов — уборка; ошибка не должна прерывать расчёт.
        }
    }

    /// <summary>
    ///     Состояние параметра кода классификатора у типа для сообщений прогона.
    /// </summary>
    private static string DescribeClassifierCode(
        ElementType type,
        TepSettings settings,
        TepCheckElementCode code,
        string label)
    {
        string value;
        try
        {
            Parameter? parameter = type.LookupParameter(settings.TypeCodeParameterName);
            value = parameter is null
                ? "нет параметра"
                : parameter.StorageType switch
                {
                    StorageType.String => parameter.AsString() ?? "не заполнен",
                    StorageType.Integer => parameter.AsInteger().ToString(),
                    StorageType.Double => parameter.AsValueString() ?? "не заполнен",
                    _ => "не текст"
                };
        }
        catch (Exception exception)
        {
            value = "ошибка чтения: " + exception.Message;
        }

        return "Тип «" + code.TypeName + "» (" + label + "): «" + settings.TypeCodeParameterName + "» = " + value + ".";
    }

    /// <summary>
    ///     Привязывает существующую Definition параметра (из «Параметров проекта») к категории типа как
    ///     параметр типа. Возвращает <see langword="true" />, если привязка уже была или удалась.
    /// </summary>
    private static bool TryBindTypeParameter(ElementType type, string parameterName)
    {
        Document? document = type.Document;
        Category? category = type.Category;
        if (document is null || category is null) return false;

        try
        {
            BindingMap bindings = document.ParameterBindings;
            DefinitionBindingMapIterator iterator = bindings.ForwardIterator();
            iterator.Reset();
            while (iterator.MoveNext())
            {
                Definition definition = iterator.Key;
                if (!string.Equals(definition.Name, parameterName, StringComparison.Ordinal)) continue;
                if (iterator.Current is not TypeBinding typeBinding) return false;
                if (typeBinding.Categories.Contains(category)) return true;

                typeBinding.Categories.Insert(category);
                bindings.ReInsert(definition, typeBinding);
                return true;
            }
        }
        catch (Exception)
        {
            return false;
        }

        return false;
    }

    /// <summary>Самый тонкий базовый тип стены — из него создаётся тонкая стена периметра.</summary>
    private static WallType? FindBaseWallType(Document document)
    {
        List<WallType> types;
        try
        {
            types = new FilteredElementCollector(document).OfClass(typeof(WallType)).Cast<WallType>().ToList();
        }
        catch (Exception)
        {
            return null;
        }

        return types
            .Where(type => type.Kind == WallKind.Basic)
            .OrderBy(type => type.Width)
            .FirstOrDefault() ?? (types.Count > 0 ? types[0] : null);
    }
}
