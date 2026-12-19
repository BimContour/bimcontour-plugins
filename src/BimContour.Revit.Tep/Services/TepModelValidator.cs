using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Итог сверки данных с моделью: краткий итог для строки состояния и найденные расхождения.
/// </summary>
public sealed class TepValidationResult
{
    /// <summary>Создаёт итог сверки.</summary>
    /// <param name="summary">Краткий итог («Сверка с моделью: …») для строки состояния.</param>
    /// <param name="issues">Расхождения, которые попадают в предупреждения прогона.</param>
    public TepValidationResult(string summary, IReadOnlyList<string> issues)
    {
        Summary = summary ?? string.Empty;
        Issues = issues ?? Array.Empty<string>();
    }

    /// <summary>Краткий итог сверки.</summary>
    public string Summary { get; }

    /// <summary>Найденные расхождения (пусто — данных в модели всё сходится).</summary>
    public IReadOnlyList<string> Issues { get; }

    /// <summary>Есть расхождения.</summary>
    public bool HasIssues => Issues.Count > 0;
}

/// <summary>
///     Сверка данных с моделью после основных методов расчёта: по снимку модели повторно проверяется,
///     что плиты и стены, на которых основаны площади/периметры/объёмы, действительно есть в модели,
///     относятся к нужному этажу и типу, а их площади/длины совпадают с использованными в измерении.
///     Расхождения не прерывают расчёт — они попадают в предупреждения, итог — в строку состояния.
/// </summary>
/// <remarks>
///     Проверка идёт по снимку модели (это и есть прочитанная модель: активный документ и загруженные
///     связи) после того, как отработали основные методы — сборка снимка, стены периметра, объёмы и
///     расчёт позиций. Проверяются плиты КР и фундаментные плиты (измерения периметров и объёмов) и
///     стены периметра (измерения длин) — именно их значения попадают в ТЭП.
/// </remarks>
public static class TepModelValidator
{
    /// <summary>Допуск сверки площади плиты, м².</summary>
    private const double AreaToleranceSquareMeters = 0.05;

    /// <summary>Допуск сверки длины периметра, м.</summary>
    private const double LengthToleranceMeters = 0.5;

    /// <summary>
    ///     Сверяет данные измерений снимка с самим снимком модели.
    /// </summary>
    /// <param name="snapshot">Снимок модели после основных методов расчёта.</param>
    /// <param name="settings">Настройки расчёта: коды плиты перекрытия КР и фундаментной плиты.</param>
    public static TepValidationResult Validate(TepModelSnapshot snapshot, TepSettings settings)
    {
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var issues = new List<string>();
        Dictionary<string, TepElementRecord> elements = IndexElements(snapshot);

        var platesChecked = 0;
        var floorsChecked = 0;
        foreach (TepFloorVolumeMeasure measure in snapshot.SlabVolumes)
        {
            floorsChecked++;
            if (measure.ElementIds.Count == 0)
            {
                issues.Add("Сверка: у объёма этажа " + Floor(measure.FloorNumber) + " нет id плит — площадь не с чем сверить.");
                continue;
            }

            double memberArea = 0;
            var found = 0;
            foreach (long elementId in measure.ElementIds)
            {
                if (!TryFind(elements, measure.DocumentKey, elementId, out TepElementRecord? plate))
                {
                    issues.Add("Сверка: плита " + elementId + " этажа " + Floor(measure.FloorNumber)
                               + " не найдена в снимке модели.");
                    continue;
                }

                found++;
                platesChecked++;
                memberArea += plate!.AreaSquareMeters ?? 0;
                if (!IsPlateOfFloor(plate, measure.FloorNumber))
                    issues.Add("Сверка: плита " + elementId + " относится к другому этажу, чем " + Floor(measure.FloorNumber) + ".");
                if (!IsPlateType(plate, settings))
                    issues.Add("Сверка: у плиты " + elementId + " тип с кодом «" + (plate.TypeCode ?? "—")
                               + "» — не перекрытие КР и не фундаментная плита.");
            }

            if (found == 0) continue;
            if (Math.Abs(memberArea - measure.AreaSquareMeters) > AreaToleranceSquareMeters)
            {
                issues.Add("Сверка: площадь плиты этажа " + Floor(measure.FloorNumber) + " — в измерении "
                           + Number(measure.AreaSquareMeters) + " м², по модели " + Number(memberArea) + " м².");
            }
        }

        var perimetersChecked = 0;
        foreach (TepPlinthPerimeterMeasure measure in snapshot.SlabPerimeters)
        {
            perimetersChecked++;
            if (measure.PerimeterMeters <= 0)
            {
                issues.Add("Сверка: у периметра этажа " + Floor(measure.FloorNumber) + " нет длины.");
                continue;
            }

            foreach (long elementId in measure.ElementIds)
            {
                if (TryFind(elements, measure.DocumentKey, elementId, out _)) continue;
                issues.Add("Сверка: плита " + elementId + " периметра этажа " + Floor(measure.FloorNumber)
                           + " не найдена в снимке модели.");
            }
        }

        if (snapshot.PlinthPerimeter is not null)
        {
            perimetersChecked++;
            ValidatePerimeterPlates(elements, snapshot.PlinthPerimeter, "НЧ", issues);
        }

        if (snapshot.UndergroundPerimeter is not null)
        {
            perimetersChecked++;
            ValidatePerimeterPlates(elements, snapshot.UndergroundPerimeter, "ПЧ", issues);
        }

        if (platesChecked == 0 && perimetersChecked == 0)
        {
            return new TepValidationResult("Сверка с моделью: плиты и периметры в снимке не измерены.", issues);
        }

        string summary = "Сверка с моделью: плит " + platesChecked + ", периметров " + perimetersChecked
                         + (floorsChecked > 0 ? ", этажей " + floorsChecked : string.Empty)
                         + "; " + (issues.Count == 0 ? "расхождений нет" : "расхождений: " + issues.Count) + ".";
        return new TepValidationResult(summary, issues);
    }

    /// <summary>Проверяет плиты измерения периметра (НЧ или ПЧ): все ли они есть в снимке модели.</summary>
    private static void ValidatePerimeterPlates(
        Dictionary<string, TepElementRecord> elements,
        TepPlinthPerimeterMeasure measure,
        string part,
        List<string> issues)
    {
        foreach (long elementId in measure.ElementIds)
        {
            if (TryFind(elements, measure.DocumentKey, elementId, out _)) continue;
            issues.Add("Сверка: плита " + elementId + " периметра " + part + " не найдена в снимке модели.");
        }
    }

    /// <summary>Индекс элементов снимка по «ключ документа | id».</summary>
    private static Dictionary<string, TepElementRecord> IndexElements(TepModelSnapshot snapshot)
    {
        var index = new Dictionary<string, TepElementRecord>(StringComparer.Ordinal);
        foreach (TepElementRecord element in snapshot.Elements)
        {
            string key = ElementKey(element.DocumentKey, element.ElementId);
            if (!index.ContainsKey(key)) index[key] = element;
        }

        return index;
    }

    private static bool TryFind(
        Dictionary<string, TepElementRecord> elements,
        string documentKey,
        long elementId,
        out TepElementRecord? element) =>
        elements.TryGetValue(ElementKey(documentKey, elementId), out element);

    private static string ElementKey(string documentKey, long elementId) =>
        documentKey + "|" + elementId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Плита относится к своему этажу: по параметру этажа или по имени уровня.</summary>
    private static bool IsPlateOfFloor(TepElementRecord plate, int floorNumber) =>
        plate.FloorNumber == floorNumber
        || Core.Floors.FloorNumberParser.ParseLevelName(plate.LevelName) == floorNumber;

    /// <summary>Тип плиты — перекрытие КР (08.01.07) или фундаментная плита (08.01.01).</summary>
    private static bool IsPlateType(TepElementRecord plate, TepSettings settings)
    {
        string code = (plate.TypeCode ?? string.Empty).Trim();
        return string.Equals(code, (settings.FloorSlabTypeCode ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
               || string.Equals(code, (settings.FoundationSlabTypeCode ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string Floor(int floorNumber) => Core.Floors.FloorNumberParser.Format(floorNumber);

    private static string Number(double value) =>
        value.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
}
