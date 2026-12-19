using System;
using System.Collections.Generic;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Model;

/// <summary>
///     Отбор элементов фасада/стен по коду классификатора их типа: стены и панели витража надземной
///     части (код начинается на «11.0») и ж/б стены КР подземной части (по настройкам).
/// </summary>
/// <remarks>
///     Правило одно на весь Core: контур ГНС (<see cref="Geometry.TepFloorGeometry" />), снимок модели
///     (Revit-слой читает дорогую геометрию панели витража только у элементов, прошедших фильтр) и
///     проверочные таблицы используют его, чтобы состав стен и панелей не расходился.
/// </remarks>
public static class TepWallCodeFilter
{
    /// <summary>
    ///     Элемент входит в контур части здания: его код классификатора начинается с одного из префиксов
    ///     (<see cref="TepSettings.UndergroundWallTypeCodes" /> для подземных этажей,
    ///     <see cref="TepSettings.AboveGroundWallTypeCodes" /> для надземных и нулевого) и не начинается
    ///     ни с одного префикса <see cref="TepSettings.ExcludedWallCodePrefixes" />.
    /// </summary>
    /// <param name="typeCode">Код классификатора типа элемента (стены или панели витража); пустой — код не заполнен.</param>
    /// <param name="floorNumber">
    ///     Номер этажа элемента; отрицательный — подземная часть, иначе надземная (и нулевой) этаж.
    /// </param>
    /// <param name="settings">Настройки расчёта с префиксами кодов.</param>
    /// <returns>
    ///     <see langword="true" /> — элемент участвует в контуре. При непустом списке префиксов элемент
    ///     без кода не включается; пустой список префиксов — без фильтра по кодам, но исключения
    ///     <see cref="TepSettings.ExcludedWallCodePrefixes" /> действуют всегда.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings" /> — <see langword="null" />.</exception>
    public static bool IsIncluded(string? typeCode, int? floorNumber, TepSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        string code = string.IsNullOrWhiteSpace(typeCode) ? string.Empty : typeCode!.Trim();
        IReadOnlyList<string> include = floorNumber is < 0
            ? settings.UndergroundWallTypeCodes
            : settings.AboveGroundWallTypeCodes;

        if (include is { Count: > 0 })
        {
            if (code.Length == 0) return false;
            var matched = false;
            foreach (string? prefix in include)
            {
                if (string.IsNullOrWhiteSpace(prefix)) continue;
                if (!code.StartsWith(prefix!.Trim(), StringComparison.OrdinalIgnoreCase)) continue;

                matched = true;
                break;
            }

            if (!matched) return false;
        }

        if (code.Length == 0) return true;

        foreach (string? prefix in settings.ExcludedWallCodePrefixes)
        {
            if (string.IsNullOrWhiteSpace(prefix)) continue;
            if (code.StartsWith(prefix!.Trim(), StringComparison.Ordinal)) return false;
        }

        return true;
    }
}
