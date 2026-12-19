using System;
using System.Collections.Generic;
using BimContour.Revit.Cutoff.Core.Settings;

namespace BimContour.Revit.Cutoff.Models;

/// <summary>Параметры операции «поднять высоту помещений до перекрытия».</summary>
public sealed class RoomHeightOptions
{
    /// <summary>Допуск сверки верха помещения с низом перекрытия, мм.</summary>
    public double UndersideToleranceMm { get; set; } = CutoffDefaults.UndersideToleranceMm;

    /// <summary>
    ///     Обрабатывать только надземные помещения. По умолчанию выключено, как в источнике
    ///     (<c>RoomHeightToSlab</c>): шаги «Проверить высоты»/«Поднять высоту» обрабатывают все
    ///     размещённые помещения. Включённый фильтр не молчит: пропущенные подземные помещения
    ///     считаются в <see cref="RoomHeightAuditResult.ExcludedUnderground" /> и
    ///     <see cref="RoomHeightApplyResult.ExcludedUnderground" />.
    /// </summary>
    public bool AboveGroundOnly { get; set; }

    /// <summary>Ограничение по уровням (id уровней); пусто — все уровни.</summary>
    public IReadOnlyList<long> LevelIds { get; set; } = Array.Empty<long>();
}

/// <summary>Статус помещения в операции подъёма высоты.</summary>
public enum RoomHeightStatus
{
    /// <summary>Помещение не размещено или без площади.</summary>
    Unplaced,

    /// <summary>Над помещением не найдено перекрытие.</summary>
    NoOverheadFloor,

    /// <summary>Не найден подходящий верхний уровень.</summary>
    NoUpperLevel,

    /// <summary>Помещение можно поднять до перекрытия.</summary>
    Ready,

    /// <summary>Верх помещения уже совпадает с низом перекрытия.</summary>
    AlreadyCorrect,

    /// <summary>Под помещением разные отметки низа перекрытия (нужна ручная проверка).</summary>
    VariableUnderside
}

/// <summary>Строка отчёта по одному помещению.</summary>
public sealed class RoomHeightRow
{
    public long RoomId { get; set; }

    public string Number { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string LevelName { get; set; } = string.Empty;

    public RoomHeightStatus Status { get; set; }

    /// <summary>Сколько точек помещения проверено лучом вверх.</summary>
    public int Samples { get; set; }

    /// <summary>В скольких точках найдено перекрытие.</summary>
    public int Hits { get; set; }

    /// <summary>Сгруппированные отметки низа перекрытия для диагностики.</summary>
    public string HitGroups { get; set; } = string.Empty;

    public long OverheadFloorId { get; set; }

    public long UpperLevelId { get; set; }

    public string UpperLevelName { get; set; } = string.Empty;

    /// <summary>Текущая отметка верха помещения, мм.</summary>
    public double CurrentTopMm { get; set; }

    /// <summary>Целевая отметка низа перекрытия, мм.</summary>
    public double TargetUndersideMm { get; set; }

    /// <summary>Целевое смещение верхнего ограничения от уровня, мм.</summary>
    public double TargetOffsetMm { get; set; }

    /// <summary>Вертикальный перенос помещения внутри группы, мм.</summary>
    public double ConstraintShiftMm { get; set; }

    /// <summary>Пояснение статуса для таблицы результатов (причина пропуска, куда поднимается).</summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>Итог проверки высот помещений (без записи в модель).</summary>
public sealed class RoomHeightAuditResult
{
    public IReadOnlyList<RoomHeightRow> Rows { get; set; } = Array.Empty<RoomHeightRow>();

    public int RoomsTotal { get; set; }

    public int Placed { get; set; }

    public IReadOnlyDictionary<RoomHeightStatus, int> ByStatus { get; set; }
        = new Dictionary<RoomHeightStatus, int>();

    /// <summary>Число помещений, которым нужна запись верхнего ограничения.</summary>
    public int ReadyCount { get; set; }

    /// <summary>
    ///     Сколько помещений не проверялось из-за включённого фильтра «только надземные» (подземные
    ///     или без габарита). Ненулевое значение показывается в сводке, чтобы пропуск не был молчаливым.
    /// </summary>
    public int ExcludedUnderground { get; set; }
}

/// <summary>Итог записи высот помещений.</summary>
public sealed class RoomHeightApplyResult
{
    public int Changed { get; set; }

    public int AlreadyCorrect { get; set; }

    public int ExcludedUnplaced { get; set; }

    /// <summary>
    ///     Сколько помещений не обрабатывалось из-за включённого фильтра «только надземные» (подземные
    ///     или без габарита); ненулевое значение показывается в сводке.
    /// </summary>
    public int ExcludedUnderground { get; set; }

    /// <summary>Помещения, которым нужна ручная проверка (переменный низ перекрытия, нет перекрытия).</summary>
    public int ManualReview { get; set; }

    public int WarningsBefore { get; set; }

    public int WarningsAfter { get; set; }

    public IReadOnlyList<RoomHeightRow> Rows { get; set; } = Array.Empty<RoomHeightRow>();
}

/// <summary>Параметры операции «3D-объёмы помещений».</summary>
public sealed class RoomVolumeOptions
{
    /// <summary>Ограничение по уровням (id уровней); пусто — все уровни.</summary>
    public IReadOnlyList<long> LevelIds { get; set; } = Array.Empty<long>();

    /// <summary>
    ///     Обрабатывать только надземные помещения. По умолчанию выключено, как в источнике
    ///     (фильтр не применяется): объёмы строятся для всех
    ///     размещённых помещений. Включённый фильтр не молчит: пропущенные подземные помещения
    ///     считаются в <see cref="RoomVolumeAuditResult.ExcludedUnderground" /> и
    ///     <see cref="RoomVolumeCreateResult.ExcludedUnderground" />.
    /// </summary>
    public bool AboveGroundOnly { get; set; }

    /// <summary>Рабочий набор объёмов помещений.</summary>
    public string WorksetName { get; set; } = CutoffDefaults.RoomVolumesWorksetName;

    /// <summary>Включать режим совместной работы, если модель не в нём.</summary>
    public bool EnableWorksharingIfNeeded { get; set; } = true;

    /// <summary>Удалять и создавать заново уже существующие объёмы плагина.</summary>
    public bool ReplaceExisting { get; set; } = true;
}

/// <summary>Итог операции с одним помещением при создании 3D-объёмов.</summary>
public enum RoomVolumeOutcome
{
    /// <summary>Геометрия построена, объём можно создавать (режим проверки).</summary>
    Ready,

    /// <summary>Объём создан (или пересоздан) в модели.</summary>
    Created,

    /// <summary>Объём уже есть (свой или сторонний) — помещение пропущено.</summary>
    SkippedExisting,

    /// <summary>Объём создать не удалось.</summary>
    Failed,

    /// <summary>Объём создан, но проверка габаритов после записи нашла расхождение.</summary>
    ValidationWarning
}

/// <summary>Строка отчёта по объёму одного помещения.</summary>
public sealed class RoomVolumeRow
{
    public long RoomId { get; set; }

    public string Number { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string LevelName { get; set; } = string.Empty;

    /// <summary>Способ построения геометрии (boundary_extrusion, exact_boundary_extrusion, ...).</summary>
    public string Method { get; set; } = string.Empty;

    public int Solids { get; set; }

    public double VolumeM3 { get; set; }

    /// <summary>Созданный в модели элемент-объём (0 — объект не создавался).</summary>
    public long DirectShapeId { get; set; }

    /// <summary>Итог операции с помещением.</summary>
    public RoomVolumeOutcome Outcome { get; set; }

    /// <summary>Ошибка построения/создания; пустая строка — ошибки нет.</summary>
    public string Error { get; set; } = string.Empty;
}

/// <summary>Итог проверки геометрии объёмов помещений.</summary>
public sealed class RoomVolumeAuditResult
{
    public int Requested { get; set; }

    public int RoomsFound { get; set; }

    public int Ready { get; set; }

    public int Failed { get; set; }

    /// <summary>
    ///     Сколько помещений не проверялось из-за включённого фильтра «только надземные» (подземные
    ///     или без габарита); ненулевое значение показывается в сводке.
    /// </summary>
    public int ExcludedUnderground { get; set; }

    public IReadOnlyList<RoomVolumeRow> Rows { get; set; } = Array.Empty<RoomVolumeRow>();
}

/// <summary>Неудача создания объёма помещения.</summary>
public sealed class RoomVolumeFailure
{
    public long RoomId { get; set; }

    public string Error { get; set; } = string.Empty;
}

/// <summary>Расхождение габаритов созданного 3D-объёма и помещения (проверка после записи).</summary>
public sealed class RoomVolumeValidationFailure
{
    public long DirectShapeId { get; set; }

    public long RoomId { get; set; }

    public int Solids { get; set; }

    public int Meshes { get; set; }

    public double BottomDeltaMm { get; set; }

    public double TopDeltaMm { get; set; }
}

/// <summary>Итог создания 3D-объёмов помещений.</summary>
public sealed class RoomVolumeCreateResult
{
    public int Requested { get; set; }

    /// <summary>
    ///     Сколько помещений не обрабатывалось из-за включённого фильтра «только надземные» (подземные
    ///     или без габарита); ненулевое значение показывается в сводке.
    /// </summary>
    public int ExcludedUnderground { get; set; }

    public IReadOnlyList<long> CreatedIds { get; set; } = Array.Empty<long>();

    public IReadOnlyList<long> SkippedExisting { get; set; } = Array.Empty<long>();

    public IReadOnlyList<RoomVolumeFailure> Failed { get; set; } = Array.Empty<RoomVolumeFailure>();

    public IReadOnlyList<RoomVolumeValidationFailure> ValidationFailures { get; set; }
        = Array.Empty<RoomVolumeValidationFailure>();

    public int WarningsBefore { get; set; }

    public int WarningsAfter { get; set; }

    /// <summary>Созданные объёмы разложены по рабочим наборам; ошибки назначения набора сюда.</summary>
    public IReadOnlyList<string> WorksetMessages { get; set; } = Array.Empty<string>();

    /// <summary>Строки отчёта по помещениям операции (итог по каждому помещению).</summary>
    public IReadOnlyList<RoomVolumeRow> Rows { get; set; } = Array.Empty<RoomVolumeRow>();

    /// <summary>
    ///     Пояснение, почему операция ничего не создавала (например, все объёмы уже есть): сводка
    ///     показывает его пользователю. Пустая строка — обычный прогон.
    /// </summary>
    public string Notice { get; set; } = string.Empty;
}
