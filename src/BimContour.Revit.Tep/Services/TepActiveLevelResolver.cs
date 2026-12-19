using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Уровень активного документа, выбранный для проверочного элемента, и смещение элемента от
///     отметки этого уровня.
/// </summary>
public sealed class TepActiveLevelPlacement
{
    /// <summary>Создаёт размещение проверочного элемента относительно уровня активного документа.</summary>
    /// <param name="level">Уровень активного документа, на который ставится проверочный элемент.</param>
    /// <param name="offsetMeters">
    ///     Смещение проверочного элемента от отметки уровня, м: отметка проверяемого элемента минус
    ///     отметка уровня. Положительное — элемент выше уровня.
    /// </param>
    /// <param name="isApproximate">
    ///     Уровень выбран по ближайшей отметке, а не по точному совпадению номера/имени: проверочный элемент
    ///     нужно сместить, и об этом сообщается пользователю.
    /// </param>
    public TepActiveLevelPlacement(Level level, double offsetMeters, bool isApproximate)
    {
        Level = level;
        OffsetMeters = offsetMeters;
        IsApproximate = isApproximate;
    }

    /// <summary>Уровень активного документа, на который ставится проверочный элемент.</summary>
    public Level Level { get; }

    /// <summary>
    ///     Смещение проверочного элемента от отметки уровня, м: отметка проверяемого элемента минус
    ///     отметка уровня. Положительное — элемент выше уровня, отрицательное — ниже.
    /// </summary>
    public double OffsetMeters { get; }

    /// <summary>Уровень выбран приблизительно — по ближайшей отметке, без точного совпадения номера/имени.</summary>
    public bool IsApproximate { get; }
}

/// <summary>
///     Выбор уровня активного документа для проверочного элемента (стены по периметру плиты КР,
///     проверочного объёма этажа, проверочной площади по контуру). Уровни активного документа читаются
///     один раз при создании резолвера, поэтому им пользуются для всех проверочных элементов Build.
/// </summary>
/// <remarks>
///     <para>
///         Плиты КР, по которым строятся проверочные элементы, могут лежать в связанной модели и на
///         уровнях, которых в активном документе нет (например, подземные уровни КЖ при надземной
///         модели АР). Поэтому резолвер сначала ищет точное совпадение номера этажа (параметр
///         <see cref="TepSettings.FloorParameterName" />, затем имя уровня), а если его нет и известна
///         отметка проверяемого элемента — берёт ближайший по отметке уровень и сообщает, насколько
///         проверочный элемент от него смещён (правила — <see cref="TepActiveLevelSelector" />).
///         Совпадение номера/имени уровня считается точным только при расхождении отметки элемента
///         с уровнем не больше 2 м: уровни в модели бывают сдвинуты относительно геометрии, и тогда
///         проверочная геометрия должна встать по фактической отметке плиты, а не по уровню.
///     </para>
///     <para>
///         Отметка проверяемого элемента — верх плиты КР из снимка модели: у плиты из связи
///         геометрическая отметка её уровня в активном документе недоступна.
///     </para>
/// </remarks>
public sealed class TepActiveLevelResolver
{
    private readonly List<Entry> _entries;
    private readonly List<TepActiveLevel> _levels;

    /// <summary>Читает уровни активного документа для выбора уровня проверочных элементов.</summary>
    /// <param name="document">Активный документ, в котором строятся проверочные элементы.</param>
    /// <param name="settings">Настройки расчёта: имя параметра с номером этажа у уровня.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="document" /> или <paramref name="settings" /> — <see langword="null" />.
    /// </exception>
    public TepActiveLevelResolver(Document document, TepSettings settings)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        _entries = Collect(document, settings);
        _levels = _entries.Select(entry => entry.Active).ToList();
    }

    /// <summary>
    ///     Выбирает уровень активного документа для проверочного элемента по номеру этажа, имени уровня
    ///     и отметке проверяемого элемента.
    /// </summary>
    /// <param name="floorNumber">Номер проверяемого этажа.</param>
    /// <param name="levelName">Имя уровня проверяемого элемента (у плиты из связи — имя уровня плиты); может отсутствовать.</param>
    /// <param name="targetElevationMeters">
    ///     Отметка проверяемого элемента, м (обычно верх плиты КР); <see langword="null" /> — отметка
    ///     неизвестна, фолбэк по ближайшему уровню невозможен.
    /// </param>
    /// <param name="requireElevationAgreement">
    ///     Проверять отметку при точном совпадении номера/имени уровня. <see langword="true" /> — для
    ///     проверочных площадей/объёмов (ставятся по отметке плиты); <see langword="false" /> — для
    ///     проверочных стен (стоят на уровне, высота по уровням).
    /// </param>
    /// <returns>
    ///     Уровень активного документа со смещением проверочного элемента или <see langword="null" />,
    ///     если подходящего уровня нет.
    /// </returns>
    public TepActiveLevelPlacement? Resolve(
        int floorNumber,
        string? levelName,
        double? targetElevationMeters,
        bool requireElevationAgreement = true)
    {
        if (_entries.Count == 0) return null;

        TepActiveLevelChoice? choice = TepActiveLevelSelector.Select(
            _levels, floorNumber, levelName, targetElevationMeters, requireElevationAgreement);
        if (choice is null) return null;

        // TepActiveLevel — экземпляр из _levels этого резолвера, поэтому Revit-уровень находится
        // сравнением по ссылке: индекса соответствия и повторного поиска по имени не нужно.
        foreach (Entry entry in _entries)
        {
            if (ReferenceEquals(entry.Active, choice.Level))
                return new TepActiveLevelPlacement(entry.Level, choice.OffsetMeters, choice.IsApproximate);
        }

        return null;
    }

    /// <summary>Читает уровни документа: номер этажа из параметра, затем из имени уровня.</summary>
    private static List<Entry> Collect(Document document, TepSettings settings)
    {
        var entries = new List<Entry>();
        List<Level> levels;
        try
        {
            levels = new FilteredElementCollector(document).OfClass(typeof(Level)).Cast<Level>().ToList();
        }
        catch (Exception)
        {
            return entries;
        }

        foreach (Level level in levels)
        {
            try
            {
                entries.Add(new Entry(
                    new TepActiveLevel(ReadLevelNumber(level, settings), level.Name ?? string.Empty, TepUnits.ToMeters(level.Elevation)),
                    level));
            }
            catch (Exception)
            {
                // Сбой чтения одного уровня не должен ронять поиск: остальные уровни остаются доступны,
                // а непрочитанный уровень просто не участвует в выборе.
            }
        }

        return entries;
    }

    /// <summary>Номер этажа уровня: из параметра этажа, затем из имени уровня.</summary>
    private static int? ReadLevelNumber(Level level, TepSettings settings)
    {
        try
        {
            Parameter? parameter = level.LookupParameter(settings.FloorParameterName);
            if (parameter is not null && parameter.HasValue)
            {
                int? fromParameter = parameter.StorageType switch
                {
                    StorageType.String => FloorNumberParser.ParseParameterValue(parameter.AsString()),
                    StorageType.Integer => parameter.AsInteger(),
                    StorageType.Double => FloorNumberParser.ParseParameterValue(parameter.AsValueString()),
                    _ => null
                };
                if (fromParameter is not null) return fromParameter;
            }
        }
        catch (Exception)
        {
            // Параметр у уровня необязателен — падаем на имя уровня.
        }

        return FloorNumberParser.ParseLevelName(level.Name);
    }

    /// <summary>Уровень активного документа и его описание для Core-селектора; связь — по ссылке.</summary>
    private sealed class Entry
    {
        public Entry(TepActiveLevel active, Level level)
        {
            Active = active;
            Level = level;
        }

        /// <summary>Описание уровня для Core-селектора.</summary>
        public TepActiveLevel Active { get; }

        /// <summary>Уровень Revit, на который ставится проверочный элемент.</summary>
        public Level Level { get; }
    }
}
