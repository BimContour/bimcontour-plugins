using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Cutoff;

/// <summary>
///     Настройки плагина «Создание отсечек», сохраняемые в
///     <c>C:\Users\Public\Documents\BimContour\Cutoff\settings.json</c>. Геометрию окна и ширины
///     колонок хранит база <see cref="UiSettings" />; здесь — рабочие наборы, допуски и профили.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>
    ///     Версия раскладки вкладок окна: 1 — вкладка «Отсечки» убрана, шаги 4–5 перенесены на
    ///     вкладку «Главное». Старые размеры окон вкладок («tab:1»…«tab:3») после сдвига индексов
    ///     больше не соответствуют своим вкладкам и сбрасываются один раз.
    /// </summary>
    public int TabLayoutVersion { get; set; }

    /// <summary>Рабочий набор 3D-объёмов помещений.</summary>
    public string RoomVolumesWorksetName { get; set; } = CutoffDefaults.RoomVolumesWorksetName;

    /// <summary>Рабочий набор отсечек.</summary>
    public string CutoffsWorksetName { get; set; } = CutoffDefaults.CutoffsWorksetName;

    /// <summary>
    ///     Включать режим совместной работы, если модель не в нём: без этого рабочие наборы создать
    ///     нельзя, а плагин обязан класть объёмы и отсечки в заданные наборы.
    /// </summary>
    public bool EnableWorksharingIfNeeded { get; set; } = true;

    /// <summary>
    ///     Обрабатывать только надземные помещения на шагах высот и объёмов. По умолчанию выключено:
    ///     как в источнике, обрабатываются все размещённые помещения.
    /// </summary>
    public bool RoomAboveGroundOnly { get; set; }

    /// <summary>Допуск сверки верха помещения с низом перекрытия, мм.</summary>
    public double RoomUndersideToleranceMm { get; set; } = CutoffDefaults.UndersideToleranceMm;

    /// <summary>Пересоздавать существующие 3D-объёмы помещений.</summary>
    public bool RoomReplaceVolumes { get; set; } = true;

    /// <summary>Сторона квадратного профиля внутренней отсечки, мм.</summary>
    public double InternalLegMm { get; set; } = CutoffDefaults.InternalLegMm;

    /// <summary>Совместимость со старыми настройками: квадратный профиль задаётся стороной.</summary>
    public double InternalThicknessMm { get; set; } = CutoffDefaults.InternalThicknessMm;

    /// <summary>Допуск поиска стен для внутренней отсечки, мм.</summary>
    public double InternalWallToleranceMm { get; set; } = CutoffDefaults.InternalWallToleranceMm;

    /// <summary>Допуск поиска опорной конструкции для внутренней отсечки, мм.</summary>
    public double InternalSupportToleranceMm { get; set; } = CutoffDefaults.InternalSupportToleranceMm;

    /// <summary>
    ///     Части имён/назначений помещений, объёмы которых не участвуют во внутренней отсечке —
    ///     через «;». По умолчанию «эксплуатируемая кровля» и «террас», как в скриптах источника:
    ///     над террасой нет вышележащего помещения.
    /// </summary>
    public string InternalExcludeRoomNames { get; set; } = CutoffDefaults.ExcludedRoomNameFragments;

    /// <summary>
    ///     Считать фасадами для внутренней отсечки только наружные стены и витражи: у внутренней
    ///     перегородки помещения есть с обеих сторон, отсечки по ней не строятся. По умолчанию включено.
    /// </summary>
    public bool InternalExteriorFacadesOnly { get; set; } = true;

    /// <summary>
    ///     Строить внутреннюю отсечку только горизонтальными отрезками по фасаду (низ/верх), без
    ///     вертикальных отрезков на примыканиях фасада к внутренним стенам и колоннам. По умолчанию
    ///     включено: вертикальные отрезки идут по внутренним стенам внутри помещений.
    /// </summary>
    public bool InternalHorizontalOnly { get; set; } = true;

    /// <summary>Пересоздавать существующую внутреннюю отсечку.</summary>
    public bool InternalReplaceExisting { get; set; } = true;

    /// <summary>Убирать дубли межэтажных рёбер объёмов.</summary>
    public bool InternalDeduplicateInterstory { get; set; } = true;

    /// <summary>Часть имени связи с фасадной моделью, из которой берутся витражи для шага 4.</summary>
    public string FacadeLinkNameContains { get; set; } = string.Empty;

    /// <summary>Код классификатора фасада у типа витража (проверка по вхождению).</summary>
    public string FacadeCode { get; set; } = CutoffDefaults.FacadeCode;

    /// <summary>Сторона квадратного профиля внешней отсечки, мм.</summary>
    public double ExternalSectionMm { get; set; } = CutoffDefaults.ExternalSectionMm;

    /// <summary>
    ///     Зазор от внешней грани витража до грани профиля внешней отсечки, мм: контур витража
    ///     смещается наружу от здания, поэтому внешняя отсечка стоит с внешней стороны.
    /// </summary>
    public double ExternalOutsideOffsetMm { get; set; } = CutoffDefaults.ExternalOutsideOffsetMm;

    /// <summary>
    ///     Отступ контура внутрь витража, мм: нижняя линия поднимается над низом витража, верхняя
    ///     опускается под верх. Верхний и нижний витражи этажей имеют общую грань, и без отступа
    ///     отсечки соседних этажей встают друг в друга.
    /// </summary>
    public double ExternalInsideOffsetMm { get; set; } = CutoffDefaults.ExternalInsideOffsetMm;

    /// <summary>
    ///     Допуск поиска фасадных стен, мм. В текущей версии не используется: внешняя отсечка
    ///     строится по контуру витражей; значение скрыто в окне и сохранено для совместимости.
    /// </summary>
    public double ExternalWallToleranceMm { get; set; } = CutoffDefaults.ExternalWallToleranceMm;

    /// <summary>
    ///     Комментарии фасада через «;»/«,»: витражи с таким значением параметра «Комментарии» не
    ///     участвуют ни во внутренней, ни во внешней отсечке. По умолчанию «Ограждение_Витраж».
    /// </summary>
    public string ExcludeFacadeComments { get; set; } = CutoffDefaults.ExcludedFacadeComment;

    /// <summary>Пересоздавать существующую внешнюю отсечку.</summary>
    public bool ExternalReplaceExisting { get; set; } = true;
}
