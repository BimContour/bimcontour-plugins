using System;
using System.Collections.Generic;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Calculation;

/// <summary>
///     Контекст одного прогона расчёта: снимок модели, настройки и уже построенная карта этажей.
///     Передаётся каждому методу расчёта позиции.
/// </summary>
public sealed class TepCalculationContext
{
    /// <summary>
    ///     Создаёт контекст расчёта.
    /// </summary>
    /// <param name="snapshot">Снимок модели.</param>
    /// <param name="settings">Настройки расчёта.</param>
    /// <param name="warnings">Предупреждения сборки снимка (незагруженные связи и т. п.).</param>
    public TepCalculationContext(TepModelSnapshot snapshot, TepSettings settings, IReadOnlyList<string> warnings)
    {
        Snapshot = snapshot;
        Settings = settings;
        Warnings = warnings;
        Floors = TepFloorMap.Build(snapshot, settings);
    }

    /// <summary>Снимок модели.</summary>
    public TepModelSnapshot Snapshot { get; }

    /// <summary>Настройки расчёта.</summary>
    public TepSettings Settings { get; }

    private Geometry.TepFloorGeometry? _geometry;

    /// <summary>Предупреждения сборки снимка.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Карта этажей прогона.</summary>
    public TepFloorMap Floors { get; }

    /// <summary>Геометрия этажей: контуры ГНС, площади и периметры (считаются лениво и кэшируются).</summary>
    public Geometry.TepFloorGeometry Geometry => _geometry ??= new Geometry.TepFloorGeometry(Snapshot, Floors, Settings);

    /// <summary>
    ///     Заголовок документа по его ключу; если документ неизвестен, возвращает ключ.
    /// </summary>
    public string GetDocumentTitle(string documentKey)
    {
        foreach (TepDocumentInfo document in Snapshot.Documents)
        {
            if (string.Equals(document.Key, documentKey, StringComparison.Ordinal)) return document.Title;
        }

        return documentKey;
    }

    /// <summary>
    ///     Заголовки документов, в которых встречаются указанные элементы (для проверочных таблиц).
    /// </summary>
    public string GetDocumentsSummary(IEnumerable<string> documentKeys)
    {
        var unique = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string key in documentKeys)
        {
            if (!seen.Add(key)) continue;
            unique.Add(GetDocumentTitle(key));
        }

        return string.Join(", ", unique);
    }
}
