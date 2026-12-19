using System;
using System.Collections.Generic;

namespace BimContour.Revit.Tep.Core.Settings;

/// <summary>
///     Настройки расчёта ТЭП. Хранятся в settings.json плагина; меняются на вкладке «Настройки».
/// </summary>
public sealed class TepSettings
{
    /// <summary>Текущая версия схемы настроек — для миграции старых файлов.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Версия схемы настроек.</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>Имя параметра экземпляра с номером этажа. По умолчанию «Demo_Номер этажа».</summary>
    public string FloorParameterName { get; set; } = "Demo_Номер этажа";

    /// <summary>
    ///     Имя параметра экземпляра (или типа) с номером корпуса. По умолчанию «Demo_Номер корпуса»:
    ///     у каждого корпуса свои ТЭП, поэтому расчёт и проверочная модель строятся по корпусу.
    /// </summary>
    public string CorpusParameterName { get; set; } = "Demo_Номер корпуса";

    /// <summary>Имя параметра экземпляра с признаком подземной части (0/1).</summary>
    public string UndergroundParameterName { get; set; } = "Demo_Подземная часть (0 или 1)";

    /// <summary>Имя категории Revit с машиноместами. По умолчанию «Парковка».</summary>
    public string ParkingCategoryName { get; set; } = "Парковка";

    /// <summary>Код по классификатору типа фундаментной плиты. По умолчанию «08.01.01».</summary>
    public string FoundationSlabTypeCode { get; set; } = "08.01.01";

    /// <summary>
    ///     Код по классификатору типа перекрытия (КР), по которому считаются высоты этажей:
    ///     высота этажа N = низ перекрытия этажа N+1 − верх перекрытия этажа N − 0,150 м.
    ///     По умолчанию «08.01.07».
    /// </summary>
    public string FloorSlabTypeCode { get; set; } = "08.01.07";

    /// <summary>Имя параметра типа с кодом по классификатору. По умолчанию «Код по классификатору».</summary>
    public string TypeCodeParameterName { get; set; } = "Код по классификатору";

    /// <summary>
    ///     Префикс кодов классификатора ж/б конструкций (по умолчанию «08.»): по ним определяется
    ///     верхняя отметка монолита для высоты надземной части.
    /// </summary>
    public string ConcreteTypeCodePrefix { get; set; } = "08.";

    /// <summary>
    ///     Префиксы кодов классификатора стен, из которых строится контур подземной части (ГНС (монолит)):
    ///     ж/б стены КР. По умолчанию «08.01.03» — стены в грунте (СВГ) и прочие стены котлована в контур
    ///     не входят, а ФП подземной части снимается её собственным контуром (см. <see cref="FoundationSlabTypeCode" />).
    ///     Пустой список — учитывать все стены, кроме <see cref="ExcludedWallCodePrefixes" />.
    /// </summary>
    public List<string> UndergroundWallTypeCodes { get; set; } = new() { "08.01.03" };

    /// <summary>
    ///     Префиксы кодов классификатора элементов фасада надземной части (ГНС (фасад)): стен и панелей
    ///     витража АР. По умолчанию «11.0» — фасадные элементы с кодами 11.01.*, 11.02.* и т. п.
    ///     Пустой список — учитывать все стены и панели, кроме <see cref="ExcludedWallCodePrefixes" />.
    /// </summary>
    public List<string> AboveGroundWallTypeCodes { get; set; } = new() { "11.0" };

    /// <summary>
    ///     Префиксы кодов классификатора стен, исключаемых из контура ГНС. По умолчанию «09.» —
    ///     перегородки и трассировка: они не должны превращаться в отдельные контуры этажа.
    /// </summary>
    public List<string> ExcludedWallCodePrefixes { get; set; } = new() { "09." };

    /// <summary>Радиус замыкания разрывов контура, м (0 — без замыкания).</summary>
    public double ContourGapClosingMeters { get; set; }

    /// <summary>Минимальная площадь внешнего контура этажа, м²; меньшие контуры отбрасываются как шум.</summary>
    public double MinimumContourAreaSquareMeters { get; set; } = 1.0;

    /// <summary>Учитывать загруженные Revit-связи активного документа.</summary>
    public bool IncludeLinkedDocuments { get; set; } = true;

    /// <summary>Первый надземный этаж, который считается типовым при поиске высоты типового этажа.</summary>
    public int TypicalFloorFirstFloor { get; set; } = 2;

    /// <summary>
    ///     Выбранные методы расчёта по позициям: ключ — id позиции, значение — id метода.
    ///     Если пары нет, используется метод по умолчанию из каталога позиций.
    /// </summary>
    public Dictionary<string, string> MethodByPosition { get; set; } = new();

    /// <summary>
    ///     Возвращает выбранный метод для позиции или <see langword="null" />, если пользователь его не менял.
    /// </summary>
    public string? GetSelectedMethod(string positionId) =>
        MethodByPosition.TryGetValue(positionId, out string? methodId) ? methodId : null;

    /// <summary>
    ///     Записывает выбранный метод расчёта позиции. Пустой или пробельный
    ///     <paramref name="methodId" /> (в том числе <see langword="null" />) удаляет запись: выбор метода
    ///     по умолчанию в настройках не хранится, и такая позиция снова считается методом по умолчанию
    ///     из каталога. Выбор переживает перезапуск плагина (settings.json) и пересчёт отчёта.
    /// </summary>
    /// <param name="positionId">Идентификатор позиции каталога ТЭП.</param>
    /// <param name="methodId">
    ///     Идентификатор выбранного метода или <see langword="null" /> (пустая строка) для возврата
    ///     к методу по умолчанию.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="positionId" /> пуст или состоит из пробелов.</exception>
    public void SetSelectedMethod(string positionId, string? methodId)
    {
        if (string.IsNullOrWhiteSpace(positionId)) throw new ArgumentException("Позиция без идентификатора.", nameof(positionId));

        if (string.IsNullOrWhiteSpace(methodId))
        {
            MethodByPosition.Remove(positionId);
            return;
        }

        MethodByPosition[positionId] = methodId!.Trim();
    }

    /// <summary>
    ///     Создаёт копию настроек (для сохранения/передачи без риска изменить рабочий экземпляр).
    /// </summary>
    public TepSettings Clone()
    {
        return new TepSettings
        {
            Version = Version,
            FloorParameterName = FloorParameterName,
            CorpusParameterName = CorpusParameterName,
            UndergroundParameterName = UndergroundParameterName,
            ParkingCategoryName = ParkingCategoryName,
            FoundationSlabTypeCode = FoundationSlabTypeCode,
            FloorSlabTypeCode = FloorSlabTypeCode,
            TypeCodeParameterName = TypeCodeParameterName,
            ConcreteTypeCodePrefix = ConcreteTypeCodePrefix,
            UndergroundWallTypeCodes = new List<string>(UndergroundWallTypeCodes),
            AboveGroundWallTypeCodes = new List<string>(AboveGroundWallTypeCodes),
            ExcludedWallCodePrefixes = new List<string>(ExcludedWallCodePrefixes),
            ContourGapClosingMeters = ContourGapClosingMeters,
            MinimumContourAreaSquareMeters = MinimumContourAreaSquareMeters,
            IncludeLinkedDocuments = IncludeLinkedDocuments,
            TypicalFloorFirstFloor = TypicalFloorFirstFloor,
            MethodByPosition = new Dictionary<string, string>(MethodByPosition)
        };
    }

    /// <summary>
    ///     Заполняет незаданные/пустые значения значениями по умолчанию — для старых settings.json.
    /// </summary>
    public void Normalize()
    {
        Version = CurrentVersion;
        if (string.IsNullOrWhiteSpace(FloorParameterName)) FloorParameterName = "Demo_Номер этажа";
        if (string.IsNullOrWhiteSpace(CorpusParameterName)) CorpusParameterName = "Demo_Номер корпуса";
        if (string.IsNullOrWhiteSpace(UndergroundParameterName)) UndergroundParameterName = "Demo_Подземная часть (0 или 1)";
        if (string.IsNullOrWhiteSpace(ParkingCategoryName)) ParkingCategoryName = "Парковка";
        if (string.IsNullOrWhiteSpace(FoundationSlabTypeCode)) FoundationSlabTypeCode = "08.01.01";
        if (string.IsNullOrWhiteSpace(FloorSlabTypeCode)) FloorSlabTypeCode = "08.01.07";
        if (string.IsNullOrWhiteSpace(TypeCodeParameterName)) TypeCodeParameterName = "Код по классификатору";
        if (string.IsNullOrWhiteSpace(ConcreteTypeCodePrefix)) ConcreteTypeCodePrefix = "08.";
        UndergroundWallTypeCodes ??= new List<string> { "08.01.03" };
        AboveGroundWallTypeCodes = MigrateAboveGroundWallTypeCodes(AboveGroundWallTypeCodes);
        ExcludedWallCodePrefixes ??= new List<string> { "09." };
        if (ContourGapClosingMeters < 0) ContourGapClosingMeters = 0;
        if (MinimumContourAreaSquareMeters <= 0) MinimumContourAreaSquareMeters = 1.0;
        if (TypicalFloorFirstFloor < 1) TypicalFloorFirstFloor = 2;
        MethodByPosition ??= new Dictionary<string, string>();
    }

    /// <summary>
    ///     Нормализует префиксы кодов фасада и переводит старый дефолт «11.» на «11.0»: фасад
    ///     надземной части — элементы фасада с кодом 11.0 (11.01.*, 11.02.*), а префикс «11.» захватывал
    ///     и чужие коды 11.1/11.2. Заменяется только ровно один непустой элемент «11.» — пользовательские
    ///     списки (в том числе пустые) не переписываются, у остальных значений обрезаются пробелы.
    /// </summary>
    private static List<string> MigrateAboveGroundWallTypeCodes(List<string>? codes)
    {
        if (codes is null) return new List<string> { "11.0" };

        var nonEmpty = new List<string>(codes.Count);
        foreach (string? code in codes)
        {
            if (string.IsNullOrWhiteSpace(code)) continue;
            nonEmpty.Add(code!.Trim());
        }

        return nonEmpty.Count == 1 && string.Equals(nonEmpty[0], "11.", StringComparison.Ordinal)
            ? new List<string> { "11.0" }
            : nonEmpty;
    }
}
