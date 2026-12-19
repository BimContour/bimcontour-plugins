namespace BimContour.Revit.Cutoff.Core.Settings;

/// <summary>
///     Имена, размеры и допуски по умолчанию для плагина «Создание отсечек». Чистые значения без
///     ссылок на Revit API, поэтому живут в Core и проверяются юнит-тестами.
/// </summary>
public static class CutoffDefaults
{
    /// <summary>Имя модуля в общем хранилище данных и в имени сборки.</summary>
    public const string PluginName = "Cutoff";

    /// <summary>Подпапка пользовательской справки в payload host'а.</summary>
    public const string DocsFolder = "Cutoff";

    /// <summary>Рабочий набор, в который попадают 3D-объёмы помещений.</summary>
    public const string RoomVolumesWorksetName = "Demo_RoomVolumes";

    /// <summary>Рабочий набор, в который попадают все отсечки (внутренние и внешние).</summary>
    public const string CutoffsWorksetName = "Demo_Cutoffs";

    /// <summary>ApplicationId создаваемых плагином 3D-объёмов помещений.</summary>
    public const string RoomVolumeApplicationId = "BimContour.Revit.Cutoff.RoomVolume";

    /// <summary>Начало текста комментария 3D-объёма помещения.</summary>
    public const string RoomVolumeCommentPrefix = "Объем помещения ";

    /// <summary>Токен с Id помещения в комментарии 3D-объёма (после него пишется id).</summary>
    public const string RoomIdCommentToken = "RoomId=";

    /// <summary>Начало текста комментария внутренней отсечки.</summary>
    public const string InternalCutoffCommentPrefix = "Demo_Внутренняя пожарная отсечка";

    /// <summary>Начало текста комментария внешней отсечки.</summary>
    public const string ExternalCutoffCommentPrefix = "Demo_Внешняя пожарная отсечка";

    /// <summary>
    ///     Токен комментария внешней отсечки с витражами-источниками: после него перечисляются
    ///     элементы, по контуру которых построен элемент.
    /// </summary>
    public const string CurtainCommentToken = "curtain=";

    /// <summary>Семейство внутренней отсечки (каркас несущий).</summary>
    public const string InternalFamilyName = "Demo_FireCutoff_Rect50_v1";

    /// <summary>Типоразмер внутренней отсечки в семействе.</summary>
    public const string InternalTypeName = "Внутренняя пожарная отсечка 50x50";

    /// <summary>Семейство внешней отсечки (каркас несущий).</summary>
    public const string ExternalFamilyName = "Demo_ExternalFireCutoff_Rect30_Centered_v2";

    /// <summary>Типоразмер внешней отсечки в семействе.</summary>
    public const string ExternalTypeName = "Внешняя пожарная отсечка 30x30";

    /// <summary>Материал внутренней отсечки, создаваемый в семействе.</summary>
    public const string InternalMaterialName = "Demo_Внутренняя отсечка_Полупрозрачная";

    /// <summary>Материал внешней отсечки, создаваемый в семействе.</summary>
    public const string ExternalMaterialName = "Demo_Внешняя отсечка_Полупрозрачная";

    /// <summary>Допуск сверки верха помещения с низом перекрытия, мм.</summary>
    public const double UndersideToleranceMm = 10;

    /// <summary>Сторона квадратного профиля внутренней отсечки, мм.</summary>
    public const double InternalLegMm = 50;

    /// <summary>Толщина профиля внутренней отсечки, мм.</summary>
    public const double InternalThicknessMm = 50;

    /// <summary>Допуск поиска стен вокруг объёма помещения для внутренней отсечки, мм.</summary>
    public const double InternalWallToleranceMm = 600;

    /// <summary>Допуск поиска опорной конструкции (перекрытия) для внутренней отсечки, мм.</summary>
    public const double InternalSupportToleranceMm = 100;

    /// <summary>Сторона квадратного профиля внешней отсечки, мм.</summary>
    public const double ExternalSectionMm = 30;

    /// <summary>
    ///     Зазор от внешней грани витража до ближайшей грани профиля внешней отсечки, мм: ось
    ///     смещается наружу на этот зазор плюс половину профиля (для стены — ещё на половину толщины).
    /// </summary>
    public const double ExternalOutsideOffsetMm = 20;

    /// <summary>
    ///     Отступ контура от краёв витража внутрь, мм: нижняя линия поднимается над низом витража,
    ///     верхняя опускается под верх. Соседние по высоте витражи имеют общую грань, и без отступа
    ///     их отсечки встают друг в друга; с отступом они расходятся на две величины отступа.
    /// </summary>
    public const double ExternalInsideOffsetMm = 50;

    /// <summary>
    ///     Минимальная площадь фасадной грани витража для построения контура, м²: мелкие грани
    ///     (торцы стены, стёкла импостов) контуром витража не считаются.
    /// </summary>
    public const double ExternalContourMinFaceAreaM2 = 0.2;

    /// <summary>
    ///     Минимальная меньшая сторона фасадной грани витража, мм: грань импоста/стойки слишком узкая,
    ///     чтобы считать её контуром витража.
    /// </summary>
    public const double ExternalContourMinSideMm = 150;

    /// <summary>
    ///     Допуск поиска фасадных стен вокруг объёма помещения, мм. В текущей версии не используется:
    ///     внешняя отсечка строится по контуру витражей; значение сохранено для совместимости настроек.
    /// </summary>
    public const double ExternalWallToleranceMm = 100;

    /// <summary>Код классификатора фасадных стен по умолчанию.</summary>
    public const string FacadeCode = "11.01.01";

    /// <summary>
    ///     Комментарии фасада, которые исключаются из построения отсечек (ни внутренней, ни
    ///     внешней): по умолчанию «Ограждение_Витраж». Список можно изменить в настройках.
    /// </summary>
    public const string ExcludedFacadeComment = "Ограждение_Витраж";

    /// <summary>Разделители списка исключаемых комментариев фасада.</summary>
    public static readonly char[] ExcludedFacadeCommentSeparators = { ';', ',' };

    /// <summary>
    ///     Части имён/назначений помещений по умолчанию, объёмы которых не участвуют во внутренней
    ///     отсечке: над эксплуатируемой кровлей и террасами нет вышележащего помещения, отсечки там
    ///     не строятся (правило из рабочих скриптов источника).
    /// </summary>
    public const string ExcludedRoomNameFragments = "эксплуатируемая кровля; террас";

    /// <summary>Разделитель списка частей имён в настройке исключаемых помещений.</summary>
    public static readonly char[] ExcludedRoomNameSeparators = { ';', ',' };

    /// <summary>Ограничение числа выделяемых в модели элементов (как в остальных модулях репозитория).</summary>
    public const int MaxSelectInRevitCount = 10000;
}
