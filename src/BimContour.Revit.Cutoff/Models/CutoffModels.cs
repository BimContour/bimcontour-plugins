using System;
using System.Collections.Generic;
using BimContour.Revit.Cutoff.Core.Settings;

namespace BimContour.Revit.Cutoff.Models;

/// <summary>Параметры построения внутренней отсечки.</summary>
public sealed class InternalCutoffOptions
{
    /// <summary>Ограничение по этажам (отметка низа плиты группируется по объёмам-источникам).</summary>
    public IReadOnlyList<long> LevelIds { get; set; } = Array.Empty<long>();

    /// <summary>Допуск поиска стен вокруг объёма, мм.</summary>
    public double WallToleranceMm { get; set; } = CutoffDefaults.InternalWallToleranceMm;

    /// <summary>Допуск поиска опорной конструкции, мм.</summary>
    public double SupportToleranceMm { get; set; } = CutoffDefaults.InternalSupportToleranceMm;

    /// <summary>Пересоздавать существующую отсечку.</summary>
    public bool ReplaceExisting { get; set; } = true;

    /// <summary>Убирать дубли межэтажных рёбер объёмов помещений.</summary>
    public bool DeduplicateInterstory { get; set; } = true;

    /// <summary>
    ///     Части имён/назначений помещений, объёмы которых не участвуют во внутренней отсечке (через
    ///     «;»). Правило из рабочих скриптов источника: над эксплуатируемой кровлей и террасами нет
    ///     вышележащего помещения, отсечки там не строятся.
    /// </summary>
    public string ExcludeRoomNames { get; set; } = CutoffDefaults.ExcludedRoomNameFragments;

    /// <summary>
    ///     Считать фасадами только наружные стены/витражи. Внутренняя перегородка или витраж,
    ///     у которых помещения есть с обеих сторон, фасадом не считается: отсечки внутри здания
    ///     не строятся. По умолчанию включено.
    /// </summary>
    public bool ExteriorFacadesOnly { get; set; } = true;

    /// <summary>
    ///     Комментарии фасада через «;»/«,»: стены и витражи с таким значением параметра
    ///     «Комментарии» не участвуют во внутренней отсечке. По умолчанию «Ограждение_Витраж».
    /// </summary>
    public string ExcludeFacadeComments { get; set; } = CutoffDefaults.ExcludedFacadeComment;

    /// <summary>
    ///     Строить только горизонтальные отрезки по фасаду (низ/верх), без вертикальных отрезков на
    ///     примыканиях фасада к внутренним стенам, простенкам и колоннам. По умолчанию включено:
    ///     вертикальные отрезки идут по внутренним стенам внутри помещений и не нужны.
    /// </summary>
    public bool HorizontalOnly { get; set; } = true;

    /// <summary>Рабочий набор отсечек.</summary>
    public string WorksetName { get; set; } = CutoffDefaults.CutoffsWorksetName;

    /// <summary>Включать режим совместной работы, если модель не в нём.</summary>
    public bool EnableWorksharingIfNeeded { get; set; } = true;

    /// <summary>Сколько экземпляров проверять на ориентацию профиля (0 — без проверки).</summary>
    public int ValidationLimit { get; set; } = 40;

    /// <summary>Считать неверную ориентацию ошибкой транзакции.</summary>
    public bool StrictValidation { get; set; }
}

/// <summary>
///     Параметры построения внешней отсечки по контуру витражей — элементов, у типа которых
///     параметр «Код по классификатору» содержит код фасада.
/// </summary>
public sealed class ExternalCutoffOptions
{
    /// <summary>Часть имени связи с фасадной моделью (обязательна, если подходящих связей несколько).</summary>
    public string FacadeLinkNameContains { get; set; } = string.Empty;

    /// <summary>Код(ы) классификатора фасада у типа витража; проверка по вхождению.</summary>
    public string FacadeCode { get; set; } = CutoffDefaults.FacadeCode;

    /// <summary>Ограничение по этажам (по уровню, на котором стоит витраж).</summary>
    public IReadOnlyList<long> LevelIds { get; set; } = Array.Empty<long>();

    /// <summary>Пересоздавать существующую внешнюю отсечку.</summary>
    public bool ReplaceExisting { get; set; } = true;

    /// <summary>
    ///     Зазор от внешней грани витража до грани профиля, мм: контур смещается наружу от здания,
    ///     поэтому внешняя отсечка стоит с внешней стороны витража.
    /// </summary>
    public double OutsideOffsetMm { get; set; } = CutoffDefaults.ExternalOutsideOffsetMm;

    /// <summary>
    ///     Отступ контура внутрь витража, мм: нижняя линия поднимается над низом, верхняя опускается
    ///     под верх. Соседние витражи имеют общую грань — с отступом их отсечки не встают друг в друга.
    /// </summary>
    public double InsideOffsetMm { get; set; } = CutoffDefaults.ExternalInsideOffsetMm;

    /// <summary>
    ///     Комментарии фасада через «;»/«,»: витражи с таким значением параметра «Комментарии» не
    ///     участвуют во внешней отсечке. По умолчанию «Ограждение_Витраж».
    /// </summary>
    public string ExcludeFacadeComments { get; set; } = CutoffDefaults.ExcludedFacadeComment;

    /// <summary>Рабочий набор отсечек.</summary>
    public string WorksetName { get; set; } = CutoffDefaults.CutoffsWorksetName;

    /// <summary>Включать режим совместной работы, если модель не в нём.</summary>
    public bool EnableWorksharingIfNeeded { get; set; } = true;
}

/// <summary>Один найденный отрезок отсечки (без записи в модель).</summary>
public sealed class CutoffSegmentRow
{
    /// <summary>Отметка низа этажа, к которому относится отрезок, мм.</summary>
    public double FloorBottomZMm { get; set; }

    /// <summary>Id объёма помещения, по границе которого найден отрезок.</summary>
    public long SourceId { get; set; }

    /// <summary>Id стены/фасадной стены, к которой привязан отрезок (0 — не определена).</summary>
    public long WallId { get; set; }

    /// <summary>Вид отрезка: horizontal / vertical / sloped (как в алгоритме-источнике).</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Тип линии Revit (Line, Arc и т.п.).</summary>
    public string CurveType { get; set; } = string.Empty;

    /// <summary>Расстояние от объёма до стены, мм.</summary>
    public double WallDistanceMm { get; set; }

    /// <summary>Длина отрезка, мм.</summary>
    public double LengthMm { get; set; }

    public double StartXMm { get; set; }

    public double StartYMm { get; set; }

    public double StartZMm { get; set; }

    public double EndXMm { get; set; }

    public double EndYMm { get; set; }

    public double EndZMm { get; set; }
}

/// <summary>Строка проверки одного этажа: сколько источников, отрезков и какой длины нашлось.</summary>
public sealed class CutoffFloorAuditRow
{
    /// <summary>Отметка низа этажа, мм.</summary>
    public double BottomZMm { get; set; }

    /// <summary>Id уровня, к которому отнесён этаж; 0 — уровень не определён.</summary>
    public long LevelId { get; set; }

    /// <summary>Имя уровня (для внутренней — помещения, для внешней — ближайший к низу этажа).</summary>
    public string LevelName { get; set; } = string.Empty;

    /// <summary>Сколько объёмов помещений (или фасадных стен) в этаже.</summary>
    public int SourceCount { get; set; }

    /// <summary>Сколько осей отсечки найдено на этаже.</summary>
    public int Segments { get; set; }

    /// <summary>Суммарная длина осей этажа, мм.</summary>
    public double LengthMm { get; set; }

    /// <summary>Число фасадных граней объёмов (внутренняя отсечка).</summary>
    public int FacadeFaces { get; set; }

    /// <summary>Число отрезков по видам.</summary>
    public IReadOnlyDictionary<string, int> ByKind { get; set; } = new Dictionary<string, int>();

    /// <summary>Причины отбраковки с числом срабатываний.</summary>
    public IReadOnlyDictionary<string, int> Excluded { get; set; } = new Dictionary<string, int>();
}

/// <summary>Итог проверки (без записи в модель) отсечки.</summary>
public sealed class CutoffAuditResult
{
    /// <summary>Сколько этажей (групп объёмов/фасадных стен) найдено.</summary>
    public int FloorCount { get; set; }

    /// <summary>Найденные отрезки.</summary>
    public IReadOnlyList<CutoffSegmentRow> Segments { get; set; } = Array.Empty<CutoffSegmentRow>();

    /// <summary>Строки по этажам: источники, число отрезков, длина, причины отбраковки.</summary>
    public IReadOnlyList<CutoffFloorAuditRow> Floors { get; set; } = Array.Empty<CutoffFloorAuditRow>();

    /// <summary>Суммарная длина отрезков, мм.</summary>
    public double TotalLengthMm { get; set; }

    /// <summary>Число отрезков по видам.</summary>
    public IReadOnlyDictionary<string, int> ByKind { get; set; } = new Dictionary<string, int>();

    /// <summary>Причины отбраковки источников/граней с числом срабатываний.</summary>
    public IReadOnlyDictionary<string, int> Excluded { get; set; } = new Dictionary<string, int>();

    /// <summary>Причины отбраковки в виде текста «причина: число».</summary>
    public string ExcludedText { get; set; } = string.Empty;

    /// <summary>Число фасадных граней, найденных для внешней отсечки.</summary>
    public int FacadeFaces { get; set; }

    /// <summary>Сообщения операции (почему этажи/источники пропущены).</summary>
    public IReadOnlyList<string> Messages { get; set; } = Array.Empty<string>();

    /// <summary>Число предупреждений Revit в документе на момент проверки.</summary>
    public int Warnings { get; set; }
}

/// <summary>Статус обработки одного этажа при построении отсечки.</summary>
public enum CutoffFloorStatus
{
    /// <summary>Отсечка этажа построена.</summary>
    Created,

    /// <summary>Отрезков не найдено, этаж пропущен.</summary>
    SkippedNoSegments,

    /// <summary>Ошибка транзакции этажа.</summary>
    Error
}

/// <summary>Результат построения отсечки на одном этаже.</summary>
public sealed class CutoffFloorBuildRow
{
    /// <summary>Отметка низа этажа, мм.</summary>
    public double BottomZMm { get; set; }

    /// <summary>Сколько отрезков запланировано.</summary>
    public int Planned { get; set; }

    /// <summary>Сколько экземпляров создано.</summary>
    public int Created { get; set; }

    /// <summary>Id созданных на этаже экземпляров — для выделения в модели из таблицы результатов.</summary>
    public IReadOnlyList<long> CreatedIds { get; set; } = Array.Empty<long>();

    /// <summary>Сколько прежних экземпляров удалено.</summary>
    public int DeletedPrevious { get; set; }

    /// <summary>Суммарная длина созданных элементов по параметру длины, мм.</summary>
    public double NativeLengthMm { get; set; }

    /// <summary>Сколько экземпляров не прошли проверку ориентации профиля.</summary>
    public int OrientationFailures { get; set; }

    public CutoffFloorStatus Status { get; set; }

    /// <summary>Сообщение об ошибке этажа (пустое — ошибки нет).</summary>
    public string Error { get; set; } = string.Empty;

    /// <summary>Примечания этажа: рабочий набор, ориентация сечения, причины пропуска.</summary>
    public IReadOnlyList<string> Messages { get; set; } = Array.Empty<string>();
}

/// <summary>Итог построения отсечки.</summary>
public sealed class CutoffBuildResult
{
    public IReadOnlyList<CutoffFloorBuildRow> Floors { get; set; } = Array.Empty<CutoffFloorBuildRow>();

    /// <summary>Всего созданных экземпляров.</summary>
    public int Elements { get; set; }

    /// <summary>Суммарная длина созданных элементов, мм.</summary>
    public double NativeLengthMm { get; set; }

    /// <summary>Всего экземпляров с неверной ориентацией профиля.</summary>
    public int OrientationFailures { get; set; }

    public int WarningsBefore { get; set; }

    public int WarningsAfter { get; set; }

    /// <summary>Сообщения по рабочим наборам и прочие примечания операции.</summary>
    public IReadOnlyList<string> Messages { get; set; } = Array.Empty<string>();
}
