using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Tep.Core.Model;

/// <summary>
///     Описание документа, участвующего в расчёте: активный документ или загруженная Revit-связь.
/// </summary>
public sealed class TepDocumentInfo
{
    /// <summary>
    ///     Создаёт описание документа.
    /// </summary>
    /// <param name="key">Ключ документа (путь + заголовок), уникальный в пределах прогона.</param>
    /// <param name="title">Заголовок документа для интерфейса.</param>
    /// <param name="path">Полный путь к файлу модели.</param>
    /// <param name="isLinked">Документ получен из Revit-связи.</param>
    /// <param name="linkName">Имя связи (для активного документа — <see langword="null" />).</param>
    public TepDocumentInfo(string key, string title, string path, bool isLinked, string? linkName)
    {
        Key = key;
        Title = title;
        Path = path;
        IsLinked = isLinked;
        LinkName = linkName;
    }

    /// <summary>Ключ документа в пределах прогона.</summary>
    public string Key { get; }

    /// <summary>Заголовок документа.</summary>
    public string Title { get; }

    /// <summary>Путь к модели.</summary>
    public string Path { get; }

    /// <summary>Документ является загруженной Revit-связью.</summary>
    public bool IsLinked { get; }

    /// <summary>Имя Revit-связи; для активного документа — <see langword="null" />.</summary>
    public string? LinkName { get; }
}

/// <summary>
///     Уровень Revit, участвующий в расчёте высот.
/// </summary>
public sealed class TepLevelInfo
{
    /// <summary>
    ///     Создаёт описание уровня.
    /// </summary>
    /// <param name="documentKey">Ключ документа, в котором находится уровень.</param>
    /// <param name="name">Имя уровня.</param>
    /// <param name="elevationMeters">Отметка уровня в метрах, если её удалось прочитать.</param>
    /// <param name="floorNumber">Номер этажа из параметра уровня, если параметр заполнен.</param>
    public TepLevelInfo(string documentKey, string name, double? elevationMeters, int? floorNumber)
    {
        DocumentKey = documentKey;
        Name = name;
        ElevationMeters = elevationMeters;
        FloorNumber = floorNumber;
    }

    /// <summary>Документ уровня.</summary>
    public string DocumentKey { get; }

    /// <summary>Имя уровня.</summary>
    public string Name { get; }

    /// <summary>Отметка уровня в метрах.</summary>
    public double? ElevationMeters { get; }

    /// <summary>Номер этажа из параметра уровня (если уровень параметризован).</summary>
    public int? FloorNumber { get; }
}

/// <summary>
///     Вид элемента в снимке модели — определяет, в каких позициях он участвует.
/// </summary>
public enum TepElementKind
{
    /// <summary>Прочий элемент.</summary>
    Other = 0,

    /// <summary>Стена (в том числе витраж).</summary>
    Wall = 1,

    /// <summary>Перекрытие/плита.</summary>
    Floor = 2,

    /// <summary>Крыша/кровля.</summary>
    Roof = 3,

    /// <summary>Колонна.</summary>
    Column = 4,

    /// <summary>Балка/ригель.</summary>
    Beam = 5,

    /// <summary>Фундаментная плита.</summary>
    FoundationSlab = 6,

    /// <summary>Машиноместо.</summary>
    Parking = 7,

    /// <summary>Помещение.</summary>
    Room = 8,

    /// <summary>Панель витража.</summary>
    CurtainPanel = 9
}

/// <summary>
///     Точка в плане (метры) — контур элемента для будущих геометрических методов.
/// </summary>
public readonly struct TepPoint2
{
    /// <summary>Создаёт точку.</summary>
    public TepPoint2(double x, double y)
    {
        X = x;
        Y = y;
    }

    /// <summary>Координата X, м.</summary>
    public double X { get; }

    /// <summary>Координата Y, м.</summary>
    public double Y { get; }
}

/// <summary>
///     Облегчённая запись элемента модели: только то, что нужно расчёту и проверке.
/// </summary>
public sealed class TepElementRecord
{
    /// <summary>
    ///     Создаёт запись элемента.
    /// </summary>
    public TepElementRecord(
        string documentKey,
        long elementId,
        string categoryName,
        TepElementKind kind,
        string? typeName,
        string? familyName,
        string? typeCode,
        int? floorNumber,
        bool? underground,
        string? levelName,
        double? minZMeters,
        double? maxZMeters,
        double? areaSquareMeters,
        double? volumeCubicMeters,
        IReadOnlyList<TepPoint2>? footprint = null,
        string? corpus = null)
    {
        DocumentKey = documentKey;
        ElementId = elementId;
        CategoryName = categoryName;
        Kind = kind;
        TypeName = typeName;
        FamilyName = familyName;
        TypeCode = typeCode;
        FloorNumber = floorNumber;
        Underground = underground;
        LevelName = levelName;
        MinZMeters = minZMeters;
        MaxZMeters = maxZMeters;
        AreaSquareMeters = areaSquareMeters;
        VolumeCubicMeters = volumeCubicMeters;
        Footprint = footprint;
        Corpus = corpus;
    }

    /// <summary>Документ элемента.</summary>
    public string DocumentKey { get; }

    /// <summary>Id элемента в его документе (для «показать в модели» и проверки).</summary>
    public long ElementId { get; }

    /// <summary>Имя категории Revit.</summary>
    public string CategoryName { get; }

    /// <summary>Вид элемента.</summary>
    public TepElementKind Kind { get; }

    /// <summary>Имя типоразмера.</summary>
    public string? TypeName { get; }

    /// <summary>Имя семейства.</summary>
    public string? FamilyName { get; }

    /// <summary>Код по классификатору типа элемента.</summary>
    public string? TypeCode { get; }

    /// <summary>Номер этажа из Demo_Номер этажа.</summary>
    public int? FloorNumber { get; }

    /// <summary>Признак подземной части из Demo_Подземная часть (0 или 1).</summary>
    public bool? Underground { get; }

    /// <summary>Имя уровня элемента.</summary>
    public string? LevelName { get; }

    /// <summary>Нижняя отметка габарита, м.</summary>
    public double? MinZMeters { get; }

    /// <summary>Верхняя отметка габарита, м.</summary>
    public double? MaxZMeters { get; }

    /// <summary>Площадь элемента (вычисляемый параметр Revit), м².</summary>
    public double? AreaSquareMeters { get; }

    /// <summary>Объём элемента (вычисляемый параметр Revit), м³.</summary>
    public double? VolumeCubicMeters { get; }

    /// <summary>Контур элемента в плане (для геометрических методов), м.</summary>
    public IReadOnlyList<TepPoint2>? Footprint { get; }

    /// <summary>
    ///     Корпус элемента из параметра <c>Demo_Номер корпуса</c> (значение как в модели, без
    ///     обрезки); <see langword="null" /> или пустая строка — корпус не задан
    ///     (<see cref="TepCorpus.UnknownName" />).
    /// </summary>
    public string? Corpus { get; }
}

/// <summary>
///     Корпус здания в снимке модели: у каждого корпуса свои ТЭП, поэтому расчёт, обобщённая модель
///     площади/периметра и проверочный след строятся отдельно по корпусу.
/// </summary>
public static class TepCorpus
{
    /// <summary>Имя группы элементов, у которых параметр корпуса не заполнен.</summary>
    public const string UnknownName = "Без корпуса";

    /// <summary>Имя корпуса в отчёте по значению параметра; пустое значение — <see cref="UnknownName" />.</summary>
    public static string Resolve(string? corpusValue) =>
        string.IsNullOrWhiteSpace(corpusValue) ? UnknownName : corpusValue!.Trim();

    /// <summary>Является ли имя группы именем «корпус не задан».</summary>
    public static bool IsUnknown(string? corpusName) =>
        string.Equals(corpusName, UnknownName, System.StringComparison.Ordinal);
}

/// <summary>
///     Снимок модели на момент расчёта: документы, уровни и элементы активного документа и загруженных связей.
///     Собирается Revit-слоем, расчёт в Core работает только с этим снимком.
/// </summary>
public sealed class TepModelSnapshot
{
    /// <summary>
    ///     Создаёт снимок.
    /// </summary>
    /// <param name="documents">Документы, участвующие в расчёте.</param>
    /// <param name="levels">Уровни документов.</param>
    /// <param name="elements">Элементы документов.</param>
    /// <param name="plinthPerimeter">
    ///     Измерение периметра НЧ по плите КР 1-го этажа (стена, построенная плагином); заполняется
    ///     Revit-слоем после сборки снимка. <see langword="null" /> — измерение не выполнялось.
    /// </param>
    /// <param name="slabPerimeters">
    ///     Измерения периметров по плитам КР всех надземных этажей (стены, построенные плагином по
    ///     внешнему контуру плиты каждого этажа). Используются позицией 12 «Площади поверхности».
    /// </param>
    /// <param name="slabVolumes">
    ///     Объёмы этажей по плитам КР (площадь плиты × высота этажа) с проверочными элементами-объёмами.
    ///     Используются позициями 13/14 «Строительный объём НЧ/ПЧ».
    /// </param>
    /// <param name="undergroundPerimeter">
    ///     Измерение периметра ПЧ по плите КР уровня ПЧ (стена, построенная плагином по внешнему контуру
    ///     плиты); заполняется Revit-слоем после сборки снимка. <see langword="null" /> — измерение не
    ///     выполнялось.
    /// </param>
    public TepModelSnapshot(
        IReadOnlyList<TepDocumentInfo> documents,
        IReadOnlyList<TepLevelInfo> levels,
        IReadOnlyList<TepElementRecord> elements,
        TepPlinthPerimeterMeasure? plinthPerimeter = null,
        IReadOnlyList<TepPlinthPerimeterMeasure>? slabPerimeters = null,
        IReadOnlyList<TepFloorVolumeMeasure>? slabVolumes = null,
        TepPlinthPerimeterMeasure? undergroundPerimeter = null)
    {
        Documents = documents;
        Levels = levels;
        Elements = elements;
        PlinthPerimeter = plinthPerimeter;
        SlabPerimeters = slabPerimeters ?? Array.Empty<TepPlinthPerimeterMeasure>();
        SlabVolumes = slabVolumes ?? Array.Empty<TepFloorVolumeMeasure>();
        UndergroundPerimeter = undergroundPerimeter;
        var corpora = BuildCorpora(elements);
        Corpora = corpora.Corpora;
        CorpusElementCounts = corpora.Counts;
        DefaultCorpus = ResolveDefaultCorpus(Corpora);
    }

    /// <summary>Документы расчёта (первый — активный).</summary>
    public IReadOnlyList<TepDocumentInfo> Documents { get; }

    /// <summary>Уровни документов.</summary>
    public IReadOnlyList<TepLevelInfo> Levels { get; }

    /// <summary>Элементы документов.</summary>
    public IReadOnlyList<TepElementRecord> Elements { get; }

    /// <summary>
    ///     Измерение периметра НЧ по плите КР 1-го этажа (стена, построенная плагином в активном
    ///     документе); <see langword="null" /> — измерение не выполнялось (например, плита не найдена
    ///     или документ открыт только для чтения). Позиция 6 использует его как основное значение.
    /// </summary>
    public TepPlinthPerimeterMeasure? PlinthPerimeter { get; }

    /// <summary>
    ///     Измерения периметров по плитам КР всех надземных этажей (стена по внешнему контуру плиты
    ///     каждого этажа). Позиция 12 «Площади поверхности» умножает периметр этажа на расстояние между
    ///     его уровнем и следующим.
    /// </summary>
    public IReadOnlyList<TepPlinthPerimeterMeasure> SlabPerimeters { get; }

    /// <summary>
    ///     Объёмы этажей по плитам КР (площадь плиты перекрытия КР × высота этажа) с проверочными
    ///     элементами-объёмами. Позиции 13/14 «Строительный объём НЧ/ПЧ» суммируют объёмы этажей
    ///     соответствующей части здания.
    /// </summary>
    public IReadOnlyList<TepFloorVolumeMeasure> SlabVolumes { get; }

    /// <summary>
    ///     Измерение периметра ПЧ по плите КР уровня ПЧ (стена, построенная плагином в активном
    ///     документе по внешнему контуру плиты); <see langword="null" /> — измерение не выполнялось
    ///     (например, плита уровня ПЧ не найдена или документ открыт только для чтения). Позиция 7
    ///     использует его как основное значение.
    /// </summary>
    public TepPlinthPerimeterMeasure? UndergroundPerimeter { get; }

    /// <summary>
    ///     Корпуса снимка: именованные корпуса в порядке убывания числа элементов (самый
    ///     представительный — первым), затем <see cref="TepCorpus.UnknownName" />, если часть элементов
    ///     корпус не задаёт. Группы без модельных элементов (встретились только у «прочего», например у
    ///     пары элементов связи) скрываются, если есть хотя бы одна группа с модельными элементами:
    ///     такие значения параметра не образуют корпус и не должны давать пустую таблицу. Порядок нужен
    ///     интерфейсу: при первом прогоне выбирается первый корпус. Пустой снимок даёт одну группу
    ///     <see cref="TepCorpus.UnknownName" />, поэтому группа всегда есть — даже в моделях без
    ///     параметра корпуса.
    /// </summary>
    public IReadOnlyList<string> Corpora { get; }

    /// <summary>
    ///     Число элементов снимка по каждому корпусу (<see cref="Corpora" />): окно показывает его
    ///     рядом с именем корпуса, чтобы почти пустые группы из связей были видны сразу.
    /// </summary>
    public IReadOnlyDictionary<string, int> CorpusElementCounts { get; }

    /// <summary>
    ///     Корпус, который выбирается по умолчанию, когда пользователь его ещё не выбирал: самый
    ///     представительный именованный корпус, и только если именованных нет — «Без корпуса».
    ///     Так первый расчёт показывает данные реального корпуса, а не случайную группу из связи.
    /// </summary>
    public string DefaultCorpus { get; }

    /// <summary>
    ///     Снимок с элементами одного корпуса: у каждого корпуса свои ТЭП. Документы и уровни
    ///     сохраняются, чтобы проверочный след и вкладка «Источники» показывали, откуда взят корпус.
    /// </summary>
    /// <param name="corpus">Имя корпуса из <see cref="Corpora" />.</param>
    public TepModelSnapshot FilterByCorpus(string corpus)
    {
        string wanted = TepCorpus.Resolve(corpus);
        var elements = new List<TepElementRecord>(Elements.Count);
        foreach (TepElementRecord element in Elements)
        {
            if (BelongsToCorpus(element, wanted)) elements.Add(element);
        }

        return new TepModelSnapshot(Documents, Levels, elements, PlinthPerimeter, SlabPerimeters, SlabVolumes, UndergroundPerimeter);
    }

    private static bool BelongsToCorpus(TepElementRecord element, string corpus)
    {
        string elementCorpus = TepCorpus.Resolve(element.Corpus);
        return string.Equals(elementCorpus, corpus, System.StringComparison.Ordinal);
    }

    private static (IReadOnlyList<string> Corpora, IReadOnlyDictionary<string, int> Counts) BuildCorpora(
        IReadOnlyList<TepElementRecord> elements)
    {
        var counts = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
        var relevant = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (TepElementRecord element in elements)
        {
            string corpus = TepCorpus.Resolve(element.Corpus);
            counts[corpus] = counts.TryGetValue(corpus, out int count) ? count + 1 : 1;
            if (element.Kind != TepElementKind.Other) relevant.Add(corpus);
        }

        // Группа без модельных элементов ничего не даёт ни одной позиции (её элементы — только
        // «прочее»): такие «корпуса» из связей не показываем, чтобы они не выглядели корпусами.
        // Но если модельных элементов нет ни в одной группе, оставляем все — иначе пропадёт весь
        // список корпусов модели.
        var named = counts.Keys.Where(name => !TepCorpus.IsUnknown(name)).ToList();
        var visible = named.Any(relevant.Contains) ? named.Where(relevant.Contains).ToList() : named;

        // Именованные корпуса — по числу элементов: первый корпус становится выбором по умолчанию,
        // и почти пустая группа из пары элементов связи не должна показывать пустую таблицу.
        visible.Sort((first, second) =>
        {
            int byCount = counts[second].CompareTo(counts[first]);
            return byCount != 0 ? byCount : System.StringComparer.OrdinalIgnoreCase.Compare(first, second);
        });
        if (visible.Count == 0 || counts.ContainsKey(TepCorpus.UnknownName)) visible.Add(TepCorpus.UnknownName);

        var corporaCounts = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
        foreach (string corpus in visible) corporaCounts[corpus] = counts.TryGetValue(corpus, out int value) ? value : 0;
        return (visible, corporaCounts);
    }

    private static string ResolveDefaultCorpus(IReadOnlyList<string> corpora)
    {
        foreach (string corpus in corpora)
        {
            if (!TepCorpus.IsUnknown(corpus)) return corpus;
        }

        return corpora.Count > 0 ? corpora[0] : TepCorpus.UnknownName;
    }

    /// <summary>Пустой снимок — используется, когда модель ещё не собрана.</summary>
    public static TepModelSnapshot Empty { get; } = new(
        new List<TepDocumentInfo>(),
        new List<TepLevelInfo>(),
        new List<TepElementRecord>());
}
