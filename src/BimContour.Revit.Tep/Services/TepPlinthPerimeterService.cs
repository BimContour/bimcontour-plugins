using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Периметры по плитам КР: по внешнему контуру плиты КР этажа строится стена — очень тонкая (1 мм)
///     и высотой этажа (расстояние между уровнем этажа и следующим уровнем Revit), — и периметром этажа
///     считается её суммарная длина. Стены остаются в модели как проверочные элементы (помечены в
///     «Комментариях») и получают код позиции: периметр НЧ — 777.06, периметр ПЧ — 777.07, стены
///     площади поверхности НЧ (позиция 12) — отдельный комплект с кодом 777.12. Кнопка «Показать контур
///     в модели» выделяет именно построенные плагином стены нужного набора. Если позиции 6/7 считаются
///     контурным методом (по граням фасада), проверочные стены строятся по внешнему контуру ГНС тем же
///     способом — периметр остаётся длиной стены, а не площадью (см. <see cref="BuildFromContours" />;
///     у этих стен свои «Комментарии» и «Марки», поэтому наборы стен двух методов не мешают друг другу).
/// </summary>
/// <remarks>
///     Работает на Revit-потоке, в собственной транзакции. Для НЧ плита КР выбирается по каждому
///     надземному уровню (это меритель площади поверхности, позиция 12: периметр НЧ — стена 1-го
///     этажа), для ПЧ — по уровню ПЧ (-1, иначе ближайший к нулю подземный уровень с плитой);
///     плита этажа — по <see cref="TepSlabPlateSelector" />: наибольшая плита и присоединённые к ней
///     соседние плиты той же отметки верха, объединяющиеся с ней в один контур (плиты, перекрывающиеся
///     в плане, — утолщения — не присоединяются). Для одной плиты стена строится по её живой геометрии
///     (включая дуги), для объединённой — по внешним контурам объединения из снимка. Если плита пришла
///     из связи, её живая геометрия недоступна — одиночная стена строится по записанному в снимке
///     контуру в плане (полиния), упрощённому перед построением. Контур перед построением стен чистится:
///     соседние коллинеарные отрезки склеиваются, вырожденные участки выбрасываются, а тесселированный
///     контур из связи упрощается (RDP) — иначе грань плиты отдаёт десятки лишних рёбер и проверочная
///     стена дробится на «ломаные» куски. Длина контура при этом не меняется (для полилинии из связи —
///     в пределах допуска упрощения). Марка стены содержит версию v2 (у комплекта площади поверхности —
///     v3): стены, построенные до перехода на очищенный контур/отдельный комплект, удаляются как
///     устаревшие. Уровень активного документа выбирает <see cref="TepActiveLevelResolver" />:
///     совпадение номера этажа/имени уровня, а если такого уровня нет и у плиты известна отметка верха —
///     ближайший по отметке уровень, и стена смещается на разницу отметок (например, плита ПЧ из связи
///     при надземной модели АР). Повторный расчёт не пересоздаёт стены: если в документе уже есть стены
///     с меткой этой плиты (у объединённой — с меткой всех её плит), их длина переиспользуется — модель
///     не меняется лишний раз, но высота приводится к высоте этажа, тип переводится на проверочный тип
///     позиции «ТЭП 777.NN» (см. <see cref="TepDemoTypes" />), а служебные параметры (Demo_Описание,
///     Demo_Длина элемента, корпус/этаж/подземная часть) и «Demo_Примечание» обновляются
///     (<see cref="TepCheckElementWriter" />). Проверочные стены не объединяются (join) с существующими
///     стенами модели и друг с другом (<c>WallUtils.DisallowWallJoinAtEnd</c>): иначе Revit на фиксации
///     не может сохранить часть соединений, транзакция откатывается и проверочных стен не остаётся.
///     Статус фиксации транзакции проверяется: при откате измерения не отдаются (иначе позиции считались
///     бы по стенам, которых нет в модели).
/// </remarks>
public sealed class TepPlinthPerimeterService
{
    /// <summary>
    ///     Высота стены периметра, м, если высоту этажа определить нельзя: у верхнего этажа нет
    ///     следующего уровня, и в площадь поверхности (позиция 12) такой этаж не входит.
    /// </summary>
    public const double FallbackWallHeightMeters = 2.0;

    /// <summary>Значение параметра «Комментарии» у построенных плагином стен периметра НЧ.</summary>
    public const string CommentsMarker = "ТЭП: периметр НЧ (можно удалить)";

    /// <summary>Значение параметра «Комментарии» у построенной плагином стены периметра ПЧ.</summary>
    public const string UndergroundCommentsMarker = "ТЭП: периметр ПЧ (можно удалить)";

    /// <summary>
    ///     Значение параметра «Комментарии» у стен периметра НЧ, построенных по контуру ГНС (контурный
    ///     метод позиции 6). Отдельный маркер: стены по контуру ГНС не должны удаляться/переиспользоваться
    ///     набором стен по плитам КР — иначе два способа расчёта периметра конфликтовали бы.
    /// </summary>
    public const string ContourCommentsMarker = "ТЭП: периметр НЧ по контуру ГНС (можно удалить)";

    /// <summary>Значение параметра «Комментарии» у стены периметра ПЧ, построенной по контуру ГНС (контурный метод позиции 7).</summary>
    public const string ContourUndergroundCommentsMarker = "ТЭП: периметр ПЧ по контуру ГНС (можно удалить)";

    /// <summary>
    ///     Значение параметра «Комментарии» у стен площади поверхности НЧ (позиция 12, плитный метод).
    ///     Отдельный маркер и отдельный набор «Марок»: комплекты позиций 6 и 12 строятся по одной
    ///     геометрии, но принадлежат разным позициям и не должны переиспользоваться/удаляться друг другом.
    /// </summary>
    public const string SurfaceCommentsMarker = "ТЭП: поверхность НЧ (можно удалить)";

    /// <summary>
    ///     «Марка» стены: версия v2 — после перехода на очищенный контур (без лишних вершин на прямых)
    ///     стены прежних версий без версии в марке удаляются как устаревшие и строятся заново.
    /// </summary>
    private const string MarkPrefix = "ТЭП-периметр НЧ v2: ";

    /// <summary>«Марка» стены периметра ПЧ, версия v2 (см. <see cref="MarkPrefix" />).</summary>
    private const string UndergroundMarkPrefix = "ТЭП-периметр ПЧ v2: ";

    /// <summary>«Марка» стены периметра НЧ по контуру ГНС (отдельный набор от стен по плитам КР).</summary>
    private const string ContourMarkPrefix = "ТЭП-периметр НЧ v2 ГНС: ";

    /// <summary>«Марка» стены периметра ПЧ по контуру ГНС (отдельный набор от стен по плитам КР).</summary>
    private const string ContourUndergroundMarkPrefix = "ТЭП-периметр ПЧ v2 ГНС: ";

    /// <summary>
    ///     «Марка» стены площади поверхности НЧ (позиция 12): свой префикс с версией v3 — набор стен
    ///     площади поверхности переиспользуется и удаляется отдельно от набора периметра НЧ (позиция 6).
    /// </summary>
    private const string SurfaceMarkPrefix = "ТЭП-поверхность НЧ v3: ";

    /// <summary>Источник периметра объединённой плиты: контур объединения из снимка модели.</summary>
    private const string MergedContourSource = "объединённый контур плит КР";

    private const double MetersPerFoot = 0.3048;
    private const double FeetPerMeter = 1.0 / MetersPerFoot;
    private const double PointToleranceMeters = 0.001;
    private const double PointToleranceFeet = PointToleranceMeters * FeetPerMeter;
    private const double HeightToleranceFeet = PointToleranceMeters * FeetPerMeter;

    /// <summary>
    ///     Допуск склейки соседних отрезков контура, м: участок короче выбрасывается, а соседние
    ///     коллинеарные отрезки объединяются в один — иначе грань плиты отдаёт десятки лишних рёбер
    ///     (вершины на прямых, участки 3…250 мм) и проверочная стена дробится на «ломаные» куски.
    /// </summary>
    private const double SegmentToleranceMeters = 0.001;

    /// <summary>
    ///     Допуск упрощения контура плиты из связи, м: контур в снимке — тесселированная полилиния
    ///     (дуги разбиты на короткие хорды), поэтому точки, отклоняющиеся от прямой меньше допуска,
    ///     выбрасываются — проверочная стена повторяет форму без дробления на десятки участков.
    /// </summary>
    private const double FootprintSimplifyToleranceMeters = 0.01;

    /// <summary>Синус угла между соседними отрезками контура, ниже которого они считаются коллинеарными.</summary>
    private const double CollinearSineTolerance = 1e-3;

    /// <summary>
    ///     Строит (или переиспользует) стены по внешнему контуру плит КР всех надземных этажей и
    ///     возвращает периметры по этажам (позиция 6, код проверочных элементов 777.06).
    /// </summary>
    /// <param name="document">Активный документ, в котором строятся стены.</param>
    /// <param name="snapshot">Снимок модели: из него выбираются плиты КР по уровням.</param>
    /// <param name="settings">Настройки расчёта: код перекрытия КР и имя параметра этажа.</param>
    /// <returns>Периметры по этажам, пояснения или ошибка.</returns>
    public TepSlabPerimeterResult BuildAll(Document document, TepModelSnapshot snapshot, TepSettings settings) =>
        Build(document, snapshot, settings, aboveGround: true, surfaceArea: false);

    /// <summary>
    ///     Строит (или переиспользует) стену по внешнему контуру плиты КР уровня ПЧ и возвращает
    ///     измерение периметра ПЧ (позиция 7, код проверочных элементов 777.07) — тот же способ
    ///     измерения, что и у периметра НЧ.
    /// </summary>
    /// <param name="document">Активный документ, в котором строится стена.</param>
    /// <param name="snapshot">Снимок модели: из него выбираются плиты КР подземных уровней.</param>
    /// <param name="settings">Настройки расчёта: код перекрытия КР и имя параметра этажа.</param>
    /// <returns>Измерение периметра ПЧ, пояснения или ошибка.</returns>
    public TepSlabPerimeterResult BuildUnderground(Document document, TepModelSnapshot snapshot, TepSettings settings) =>
        Build(document, snapshot, settings, aboveGround: false, surfaceArea: false);

    /// <summary>
    ///     Строит (или переиспользует) отдельный комплект стен площади поверхности НЧ (позиция 12,
    ///     плитный метод, код проверочных элементов 777.12): стены по внешнему контуру плит КР всех
    ///     надземных этажей, высотой этажа. На каждый участок пишется его длина × высота этажа (м²) —
    ///     вклад участка в площадь поверхности. Комплект помечен своим маркером в «Комментариях» и своим
    ///     префиксом «Марки», поэтому строится/удаляется независимо от стен периметра НЧ (позиция 6),
    ///     хотя геометрия у них одна.
    /// </summary>
    /// <param name="document">Активный документ, в котором строятся стены.</param>
    /// <param name="snapshot">Снимок модели: из него выбираются плиты КР всех надземных этажей.</param>
    /// <param name="settings">Настройки расчёта: код перекрытия КР и имя параметра этажа.</param>
    /// <returns>Измерения по этажам (длины стен), пояснения или ошибка.</returns>
    public TepSlabPerimeterResult BuildSurfaceArea(Document document, TepModelSnapshot snapshot, TepSettings settings) =>
        Build(document, snapshot, settings, aboveGround: true, surfaceArea: true);

    /// <summary>
    ///     Общий механизм проверочных стен по плитам КР: НЧ — стены по плитам всех надземных этажей
    ///     (периметр НЧ, либо комплекс площади поверхности НЧ), ПЧ — стена по плите уровня ПЧ. Набор
    ///     стен задаёт маркер в «Комментариях», префикс «Марки», код проверочного элемента и вид
    ///     расчётной величины (длина участка или длина × высота этажа).
    /// </summary>
    private TepSlabPerimeterResult Build(
        Document document,
        TepModelSnapshot snapshot,
        TepSettings settings,
        bool aboveGround,
        bool surfaceArea)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        string marker = surfaceArea ? SurfaceCommentsMarker : aboveGround ? CommentsMarker : UndergroundCommentsMarker;
        string markPrefix = surfaceArea ? SurfaceMarkPrefix : aboveGround ? MarkPrefix : UndergroundMarkPrefix;
        TepCheckElementCode code = TepCheckElementCatalog.Required(
            surfaceArea
                ? "surface-area-above"
                : aboveGround ? "perimeter-above-ground" : "perimeter-underground");
        TepUnit unit = surfaceArea ? TepUnit.SquareMeter : TepUnit.Meter;
        string partName = aboveGround ? "НЧ" : "ПЧ";
        string elementLabel = surfaceArea ? "стены площади поверхности НЧ" : "стены периметра " + partName;
        var messages = new List<string>();
        if (document.IsReadOnly)
        {
            return new TepSlabPerimeterResult(
                messages,
                "Активный документ открыт только для чтения — построить " + elementLabel + " нельзя.");
        }

        IReadOnlyList<TepSlabPlate> plates = aboveGround
            ? SelectPlates(snapshot, settings)
            : SelectUndergroundPlate(snapshot, settings);
        if (plates.Count == 0)
        {
            return new TepSlabPerimeterResult(
                messages,
                "В модели не найдены плиты КР (код «" + settings.FloorSlabTypeCode + "») "
                + (aboveGround ? "на уровнях надземных этажей" : "на уровне ПЧ")
                + " — " + elementLabel + " строить не из чего.");
        }

        // Высота проверочной стены — высота этажа, на которую умножается периметр в позиции 12:
        // расстояние между уровнем этого этажа и следующим уровнем Revit. У верхнего этажа
        // следующего уровня нет — стена строится резервной высоты и в поверхность не входит.
        // У уровня ПЧ следующий уровень — 1-й этаж (+0,000), высота стены равна высоте -1 этажа.
        // Высота берётся именно по уровням, а не по отметкам плит: стены стоят на уровнях (см. ниже),
        // и высота по уровням делает их соседними без перекрытия — иначе Revit откатывает построение.
        TepFloorMap floors = TepFloorMap.Build(snapshot, settings);
        var wallHeightsMeters = new Dictionary<int, double>(plates.Count);
        var floorsWithoutHeight = new List<int>();
        foreach (TepSlabPlate plate in plates)
        {
            if (floors.Find(plate.FloorNumber)?.ElevationMeters is double currentElevation
                && floors.GetNextElevation(plate.FloorNumber) is double nextElevation
                && nextElevation > currentElevation)
            {
                wallHeightsMeters[plate.FloorNumber] = nextElevation - currentElevation;
                continue;
            }

            wallHeightsMeters[plate.FloorNumber] = FallbackWallHeightMeters;
            floorsWithoutHeight.Add(plate.FloorNumber);
        }

        // Стены периметра этой части здания: у НЧ и ПЧ свои пометки в «Комментариях», поэтому
        // стены одной части не переиспользуются и не удаляются другой.
        List<Wall> existingWalls = FindPerimeterWalls(document, marker);
        var existingByKey = new Dictionary<string, List<Wall>>(StringComparer.Ordinal);
        var orphanWalls = new List<Wall>();
        foreach (Wall wall in existingWalls)
        {
            if (TepPerimeterWallMark.TryParse(ReadWallMark(wall), markPrefix, out string? key)) existingByKey[key!] = existingByKey.TryGetValue(key!, out List<Wall>? list) ? AddToList(list, wall) : new List<Wall> { wall };
            else orphanWalls.Add(wall);
        }

        var measures = new List<TepPlinthPerimeterMeasure>(plates.Count);
        var toCreate = new List<(TepSlabPlate Plate, TepActiveLevelPlacement Placement)>();
        var reusedWalls = new List<Wall>();
        var reusedWallHeights = new List<(Wall Wall, int FloorNumber, double HeightFeet, double HeightMeters)>();
        var reusedFloors = 0;
        var mergedPlates = 0;

        // Уровень активного документа для проверочных стен: стены ставятся ровно на уровень этажа
        // (точное совпадение номера/имени, без проверки отметки), а смещение на отметку плиты — только
        // для плит из связей, у которых такого уровня нет. Высота стены считается по уровням, поэтому
        // смещение «на верх плиты» делало бы соседние стены перекрывающимися, и Revit откатывал
        // транзакцию построения (проверено на A: RolledBack при смещении +5,4 м). Уровни читаются
        // один раз на весь Build.
        var levelResolver = new TepActiveLevelResolver(document, settings);
        foreach (TepSlabPlate plate in plates)
        {
            TepActiveLevelPlacement? placement = levelResolver.Resolve(
                plate.FloorNumber, plate.LevelName, plate.TopZMeters, requireElevationAgreement: false);
            if (placement is null)
            {
                messages.Add("Этаж " + FloorNumberParser.Format(plate.FloorNumber)
                             + ": в активном документе нет уровня с этим номером — стену не поставить.");
                continue;
            }

            if (placement.IsApproximate) messages.Add(ApproximateMessage(plate.FloorNumber, placement));

            string key = BuildPlateKey(plate);
            if (existingByKey.TryGetValue(key, out List<Wall>? reused) && reused.Count > 0)
            {
                double reusedLength = reused.Sum(WallLengthMeters);
                if (reusedLength > 0)
                {
                    existingByKey.Remove(key);
                    reusedWalls.AddRange(reused);
                    double heightMeters = wallHeightsMeters[plate.FloorNumber];
                    reusedWallHeights.AddRange(reused.Select(wall => (
                        Wall: wall,
                        FloorNumber: plate.FloorNumber,
                        HeightFeet: heightMeters * FeetPerMeter,
                        HeightMeters: heightMeters)));
                    measures.Add(CreateMeasure(plate, placement.Level, reusedLength, reused.Select(wall => wall.Id.ToLong()).ToList(), "стена по плите КР", null));
                    reusedFloors++;
                    if (plate.IsMerged) mergedPlates++;
                    continue;
                }
            }

            toCreate.Add((plate, placement));
        }

        List<Wall> staleWalls = orphanWalls;
        foreach (List<Wall> walls in existingByKey.Values) staleWalls.AddRange(walls);

        // Рабочий набор «ТЭП»: переиспользуемые стены прошлых прогонов тоже переносим в него,
        // поэтому транзакция нужна и тогда, когда создавать/удалять нечего.
        WorksetId? existingWorkset = TepWorksetScope.FindExisting(document);
        bool worksetFix = document.IsWorkshared
                          && (existingWorkset is null
                              || reusedWalls.Any(wall => TepWorksetScope.NeedsFix(wall, existingWorkset)));

        // Все проверочные стены — на проверочном типе позиции («ТЭП 777.NN»): переиспользуемые стены
        // прошлых прогонов (в том числе на прежнем типе «ТЭП_Периметр_НЧ») тоже переводятся на него.
        WallType? existingType = TepDemoTypes.FindWallType(document, code.TypeName);
        bool typeFix = reusedWalls.Count > 0
                       && (existingType is null
                           || reusedWalls.Any(wall => wall.GetTypeId() != existingType.Id));

        // Стены прошлых версий построены высотой 2000 мм — высота переиспользуемых стен приводится
        // к высоте этажа.
        bool heightFix = reusedWallHeights.Any(target => HasDifferentHeight(target.Wall, target.HeightFeet));

        // «Demo_Примечание» и служебные параметры переиспользуемых стен обновляются, только если
        // значение отличается: иначе повторный расчёт помечал бы документ изменённым без необходимости.
        bool notesFix = reusedWallHeights.Any(target => TepCheckElementNote.NeedsUpdate(
            target.Wall,
            CheckValueMeters(target.Wall, target.HeightMeters, surfaceArea),
            unit));

        if (toCreate.Count > 0 || staleWalls.Count > 0 || worksetFix || typeFix || heightFix || notesFix)
        {
            using var transaction = new Transaction(
                document,
                surfaceArea
                    ? "ТЭП: стены площади поверхности НЧ"
                    : aboveGround
                        ? "ТЭП: стены по периметру плит КР этажей"
                        : "ТЭП: стена по периметру плиты КР уровня ПЧ");
            try
            {
                transaction.Start();

                // Предупреждения Revit на время построения стен удаляются, а не разрешаются: при
                // подавленных диалогах (и тем более при внешнем failure-скоупе расчёта, который
                // откатывает транзакцию на любое failure-сообщение) предупреждение, например
                // «Элементы имеют повторяющиеся значения «Марка»», откатывало транзакцию построения —
                // Commit возвращал RolledBack, стен в модели не оставалось, а их длины всё равно
                // попадали в измерение. Пометки стен теперь ещё и уникальные (см. CreateWalls), но
                // препроцессор защищает и от других предупреждений. Разрешаемые ошибки (ошибки
                // объединения стен) препроцессор разрешает средствами Revit.
                FailureHandlingOptions failureOptions = transaction.GetFailureHandlingOptions();
                failureOptions.SetFailuresPreprocessor(new TepWarningSuppressor());
                failureOptions.SetClearAfterRollback(true);
                transaction.SetFailureHandlingOptions(failureOptions);

                TepWorksetScope workset = TepWorksetScope.Enter(document, messages);
                foreach (Wall wall in reusedWalls) workset.Apply(wall);

                // У переиспользуемых стен прошлых прогонов снимаем прежние объединения: иначе они
                // снова дают ошибки join при фиксации/удалении и транзакция откатывается.
                foreach (Wall wall in reusedWalls) DisallowWallJoins(wall);

                // Служебные параметры проверочных стен: Demo_Описание, Demo_Длина элемента (расчётная
                // величина позиции), корпус/этаж/подземная часть — best-effort, причины сбоя записи
                // попадают в сообщения прогона. Здесь же обновляется «Demo_Примечание» (величина с единицей).
                var writer = new TepCheckElementWriter(settings, messages);
                string? corpus = snapshot.DefaultCorpus;
                bool underground = !aboveGround;
                foreach ((Wall wall, int floorNumber, _, double heightMeters) in reusedWallHeights)
                {
                    writer.Apply(wall, code, CheckValueMeters(wall, heightMeters, surfaceArea), unit, corpus, floorNumber, underground);
                }

                int removed = DeleteWalls(document, staleWalls);
                if (removed > 0) messages.Add("Предыдущие " + elementLabel + " заменены (удалено: " + removed + ").");

                WallType? wallType = TepDemoTypes.GetOrCreateWallType(document, settings, code, messages);
                if (wallType is null)
                {
                    transaction.RollBack();
                    return new TepSlabPerimeterResult(messages, "В документе нет типа стены — " + elementLabel + " не из чего создать.");
                }

                int retyped = RetypeWalls(reusedWalls, wallType.Id);
                if (retyped > 0)
                {
                    messages.Add("Проверочные " + elementLabel + " переведены на тип «" + code.TypeName + "»: " + retyped + ".");
                    TepDemoTypes.DeleteUnusedTypes(document, messages);
                }

                int resized = ApplyWallHeights(reusedWallHeights.Select(item => (item.Wall, item.HeightFeet)).ToList());
                if (resized > 0)
                {
                    messages.Add("Высота " + elementLabel + " приведена к высоте этажа: " + resized + ".");
                }

                var createdCurves = 0;
                var failedCurves = 0;
                var createdWalls = new List<Wall>();
                foreach ((TepSlabPlate plate, TepActiveLevelPlacement placement) in toCreate)
                {
                    Level level = placement.Level;
                    string source;
                    string? curvesNote;
                    List<Curve> curves;
                    if (plate.IsMerged)
                    {
                        curves = ReadContourCurves(plate.OuterContours, level);
                        source = MergedContourSource;
                        curvesNote = null;
                    }
                    else
                    {
                        curves = ResolveCurves(document, snapshot, plate.Anchor, level, out source, out curvesNote);
                    }

                    if (curves.Count == 0)
                    {
                        messages.Add("Этаж " + FloorNumberParser.Format(plate.FloorNumber)
                                     + ": не удалось прочитать внешний контур плиты КР — стена не построена.");
                        continue;
                    }

                    string plateKey = BuildPlateKey(plate);
                    double heightMeters = wallHeightsMeters[plate.FloorNumber];

                    // Кривые остаются на плоскости уровня, а смещение плиты от уровня (плита из связи)
                    // передаётся в Wall.Create: так стена встаёт на отметку плиты, а не уровня.
                    double offsetFeet = placement.OffsetMeters * FeetPerMeter;
                    List<Wall> walls = CreateWalls(
                        document, curves, wallType.Id, level, marker, markPrefix, plateKey, heightMeters, offsetFeet,
                        code, unit, surfaceArea, plate.FloorNumber, underground, corpus, writer, out int failed);
                    foreach (Wall wall in walls) workset.Apply(wall);
                    createdWalls.AddRange(walls);
                    failedCurves += failed;
                    createdCurves += curves.Count;
                    if (walls.Count == 0)
                    {
                        messages.Add("Этаж " + FloorNumberParser.Format(plate.FloorNumber)
                                     + ": Revit не принял ни одного участка контура плиты — стена не построена.");
                        continue;
                    }

                    double length = walls.Sum(WallLengthMeters);
                    var notes = new List<string>();
                    if (!string.IsNullOrWhiteSpace(curvesNote)) notes.Add(curvesNote!);
                    if (failed > 0) notes.Add("часть контура не построена (" + failed + " участков)");
                    measures.Add(CreateMeasure(plate, level, length, walls.Select(wall => wall.Id.ToLong()).ToList(), source,
                        notes.Count == 0 ? null : string.Join("; ", notes) + "."));
                    if (plate.IsMerged) mergedPlates++;
                }

                TransactionStatus status = transaction.Commit();

                // Статус фиксации проверяется обязательно: при failure-обработке Revit может откатить
                // транзакцию, не выбрасывая исключение (Commit возвращает RolledBack). Измерения
                // откатанных стен отдавать в расчёт нельзя — иначе позиции 6/7/12 показывают длину
                // стен, которых нет в модели (это и давало «Стены периметра не найдены» после
                // успешного, на вид, расчёта).
                if (status != TransactionStatus.Committed)
                {
                    return new TepSlabPerimeterResult(
                        messages,
                        "Проверочные " + elementLabel + " не построены: Revit откатил транзакцию построения ("
                        + status + ").");
                }

                // После успешной фиксации проверяем, что созданные стены действительно остались в
                // документе: измерение не должно выдавать длину стен, которых в модели нет.
                int lostWalls = CountMissingElements(document, createdWalls);
                if (lostWalls > 0)
                {
                    int lostFloors = DropMeasuresWithoutWalls(document, measures);
                    messages.Add("Revit удалил построенные " + elementLabel + " (" + lostWalls
                                 + " участков) — в модели их нет"
                                 + (lostFloors > 0 ? ", не измерены этажи: " + lostFloors : string.Empty) + ".");
                }

                if (toCreate.Count > 0)
                {
                    messages.Add("Построены " + elementLabel + ": "
                                 + (aboveGround
                                     ? "этажей " + toCreate.Count.ToString(CultureInfo.InvariantCulture) + ", участков "
                                     : "участков ")
                                 + createdCurves + (reusedFloors > 0 ? ", переиспользовано этажей: " + reusedFloors : "")
                                 + (mergedPlates > 0 ? ", объединённых плит: " + mergedPlates : "") + ".");
                }
                else if (worksetFix)
                {
                    messages.Add("Проверочные " + elementLabel + " перенесены в рабочий набор «"
                                 + TepConstants.CheckWorksetName + "»: этажей " + reusedFloors + ".");
                }

                if (failedCurves > 0)
                {
                    messages.Add("Не удалось построить участков контура: " + failedCurves
                                 + " — расчётные величины неполные.");
                }
            }
            catch (Exception exception)
            {
                try
                {
                    if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
                }
                catch (Exception)
                {
                    // Транзакция уже отменена/закрыта — исходная ошибка важнее.
                }

                return new TepSlabPerimeterResult(
                    messages,
                    "Не удалось построить " + elementLabel + ": " + exception.Message);
            }
        }
        else if (reusedFloors > 0)
        {
            messages.Add(aboveGround
                ? "Проверочные " + elementLabel + " уже построены плагином: этажей " + reusedFloors + "."
                : "Проверочная стена периметра ПЧ уже построена плагином.");
        }

        measures.Sort((first, second) => first.FloorNumber.CompareTo(second.FloorNumber));
        if (measures.Count == 0)
        {
            return new TepSlabPerimeterResult(
                messages,
                "Ни по одному этажу не удалось построить стену — "
                + (surfaceArea ? "проверочная площадь поверхности не построена." : "периметры не измерены."));
        }

        var fallbackFloors = floorsWithoutHeight
            .Where(floorNumber => measures.Any(measure => measure.FloorNumber == floorNumber))
            .ToList();
        if (fallbackFloors.Count > 0)
        {
            messages.Add((aboveGround ? "Этажи без следующего уровня" : "Уровень ПЧ без следующего уровня")
                         + " — стены периметра высотой "
                         + (FallbackWallHeightMeters * 1000).ToString("0", CultureInfo.InvariantCulture)
                         + " мм" + (aboveGround ? " (в площадь поверхности эти этажи не входят)" : string.Empty)
                         + ": " + string.Join(", ", fallbackFloors.Select(FloorNumberParser.Format)) + ".");
        }

        return new TepSlabPerimeterResult(measures, messages);
    }

    /// <summary>
    ///     Строит (или переиспользует) проверочные стены по внешнему контуру ГНС этажей — для периметра
    ///     НЧ (позиция 6) и ПЧ (позиция 7), когда периметр считается контурным методом (по граням
    ///     фасада, а не по плите КР). Периметр — это длина стены, поэтому проверочная геометрия при любом
    ///     методе остаётся стеной: стена идёт по контуру ГНС, её суммарная длина равна значению позиции.
    /// </summary>
    /// <remarks>
    ///     Стены помечаются отдельными «Комментариями» (<see cref="ContourCommentsMarker" /> /
    ///     <see cref="ContourUndergroundCommentsMarker" />) и отдельными префиксами «Марки», поэтому не
    ///     путаются со стенами по плитам КР: два набора переиспользуются и удаляются независимо. Высота
    ///     стены — высота этажа (расстояние до следующего уровня, иначе <see cref="FallbackWallHeightMeters" />);
    ///     уровень активного документа и смещение выбирает <see cref="TepActiveLevelResolver" /> (точное
    ///     совпадение номера этажа/имени либо ближайший по отметке уровень). Повторный вызов переиспользует
    ///     стены прошлых версий (переводит на проверочный тип, приводит высоту, обновляет «Примечание»),
    ///     осиротевшие стены удаляет. Транзакция идёт через failure-препроцессор
    ///     <see cref="TepWarningSuppressor" />; статус фиксации и сохранность стен проверяются.
    /// </remarks>
    /// <param name="document">Активный документ, в котором строятся проверочные стены.</param>
    /// <param name="snapshot">Снимок модели: уровни для имён этажей и высоты этажей.</param>
    /// <param name="settings">Настройки расчёта: тип проверочной стены и параметры этажей.</param>
    /// <param name="contours">Контуры ГНС этажей, по которым строятся стены; пустой список — ошибка.</param>
    /// <param name="aboveGround">Часть здания: <see langword="true" /> — НЧ, <see langword="false" /> — ПЧ.</param>
    /// <returns>Id построенных/переиспользованных стен и сообщения либо ошибка.</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="document" />, <paramref name="snapshot" />, <paramref name="settings" /> или
    ///     <paramref name="contours" /> — <see langword="null" />.
    /// </exception>
    public TepContourDemoResult BuildFromContours(
        Document document,
        TepModelSnapshot snapshot,
        TepSettings settings,
        IReadOnlyList<TepFloorContour> contours,
        bool aboveGround)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (contours is null) throw new ArgumentNullException(nameof(contours));

        string marker = aboveGround ? ContourCommentsMarker : ContourUndergroundCommentsMarker;
        string markPrefix = aboveGround ? ContourMarkPrefix : ContourUndergroundMarkPrefix;
        string partName = aboveGround ? "НЧ" : "ПЧ";
        TepCheckElementCode code = TepCheckElementCatalog.Required(
            aboveGround ? "perimeter-above-ground" : "perimeter-underground");
        const TepUnit unit = TepUnit.Meter;
        var messages = new List<string>();
        if (document.IsReadOnly)
        {
            return new TepContourDemoResult(
                error: "Активный документ открыт только для чтения — построить проверочные стены по контуру ГНС нельзя.");
        }

        if (contours.Count == 0)
        {
            return new TepContourDemoResult(
                error: "Нет контуров ГНС для проверочных стен периметра " + partName + " — выполните расчёт заново.");
        }

        // Высота проверочной стены — высота этажа, на которую умножается периметр в позиции 12
        // (у контурных методов позиций 6/7 высота нужна только для наглядности стены).
        TepFloorMap floorMap = TepFloorMap.Build(snapshot, settings);

        // Стены этой части здания по контуру ГНС: свои «Комментарии» и «Марки», поэтому наборы стен
        // плитного и контурного методов не переиспользуются друг из друга.
        List<Wall> existingWalls = FindPerimeterWalls(document, marker);
        var existingByKey = new Dictionary<string, List<Wall>>(StringComparer.Ordinal);
        var orphanWalls = new List<Wall>();
        foreach (Wall wall in existingWalls)
        {
            if (TepPerimeterWallMark.TryParse(ReadWallMark(wall), markPrefix, out string? key))
            {
                existingByKey[key!] = existingByKey.TryGetValue(key!, out List<Wall>? list)
                    ? AddToList(list, wall)
                    : new List<Wall> { wall };
            }
            else
            {
                orphanWalls.Add(wall);
            }
        }

        var toCreate = new List<(TepFloorContour Contour, TepActiveLevelPlacement Placement)>();
        var reusedWalls = new List<Wall>();
        var reusedWallHeights = new List<(Wall Wall, int FloorNumber, double HeightFeet, double HeightMeters)>();
        var floorsWithoutHeight = new List<int>();
        var createdWalls = new List<Wall>();
        var createdFloorCount = 0;
        var wallHeightsMeters = new Dictionary<int, double>(contours.Count);

        var levelResolver = new TepActiveLevelResolver(document, settings);
        foreach (TepFloorContour contour in contours)
        {
            int floorNumber = contour.FloorNumber;
            TepActiveLevelPlacement? placement = levelResolver.Resolve(
                floorNumber, LevelNameOf(snapshot, floorNumber), contour.ElevationMeters);
            if (placement is null)
            {
                messages.Add("Этаж " + FloorNumberParser.Format(floorNumber)
                             + ": в активном документе нет уровня с этим номером — стену по контуру ГНС не поставить.");
                continue;
            }

            if (placement.IsApproximate) messages.Add(ApproximateMessage(floorNumber, placement));

            double? heightMeters = FloorHeightMeters(floorMap, floorNumber);
            if (heightMeters is null) floorsWithoutHeight.Add(floorNumber);
            wallHeightsMeters[floorNumber] = heightMeters ?? FallbackWallHeightMeters;

            string key = ContourKey(floorNumber);
            if (existingByKey.TryGetValue(key, out List<Wall>? reused) && reused.Count > 0)
            {
                double reusedLength = reused.Sum(WallLengthMeters);
                if (reusedLength > 0)
                {
                    existingByKey.Remove(key);
                    reusedWalls.AddRange(reused);
                    double floorHeightMeters = wallHeightsMeters[floorNumber];
                    reusedWallHeights.AddRange(reused.Select(wall => (
                        Wall: wall,
                        FloorNumber: floorNumber,
                        HeightFeet: floorHeightMeters * FeetPerMeter,
                        HeightMeters: floorHeightMeters)));
                    continue;
                }
            }

            toCreate.Add((contour, placement));
        }

        List<Wall> staleWalls = orphanWalls;
        foreach (List<Wall> walls in existingByKey.Values) staleWalls.AddRange(walls);

        WorksetId? existingWorkset = TepWorksetScope.FindExisting(document);
        bool worksetFix = document.IsWorkshared
                          && (existingWorkset is null
                              || reusedWalls.Any(wall => TepWorksetScope.NeedsFix(wall, existingWorkset)));

        WallType? existingType = TepDemoTypes.FindWallType(document, code.TypeName);
        bool typeFix = reusedWalls.Count > 0
                       && (existingType is null
                           || reusedWalls.Any(wall => wall.GetTypeId() != existingType.Id));

        bool heightFix = reusedWallHeights.Any(target => HasDifferentHeight(target.Wall, target.HeightFeet));
        bool notesFix = reusedWallHeights.Any(target => TepCheckElementNote.NeedsUpdate(
            target.Wall, WallLengthMeters(target.Wall), unit));

        if (toCreate.Count > 0 || staleWalls.Count > 0 || worksetFix || typeFix || heightFix || notesFix)
        {
            using var transaction = new Transaction(
                document,
                aboveGround
                    ? "ТЭП: проверочные стены периметра НЧ по контуру ГНС"
                    : "ТЭП: проверочная стена периметра ПЧ по контуру ГНС");
            try
            {
                transaction.Start();

                // Тот же failure-препроцессор, что и у стен по плитам КР: предупреждения удаляются, а
                // разрешаемые ошибки объединения стен разрешаются средствами Revit — иначе Commit
                // откатится и проверочных стен не останется.
                FailureHandlingOptions failureOptions = transaction.GetFailureHandlingOptions();
                failureOptions.SetFailuresPreprocessor(new TepWarningSuppressor());
                failureOptions.SetClearAfterRollback(true);
                transaction.SetFailureHandlingOptions(failureOptions);

                TepWorksetScope workset = TepWorksetScope.Enter(document, messages);
                foreach (Wall wall in reusedWalls) workset.Apply(wall);

                // У переиспользуемых стен прошлых прогонов снимаем прежние объединения и записываем
                // служебные параметры: длина участка — расчётная величина периметра (Demo_Длина элемента,
                // Demo_Примечание, описание, корпус/этаж/подземная часть).
                var writer = new TepCheckElementWriter(settings, messages);
                string? corpus = snapshot.DefaultCorpus;
                bool underground = !aboveGround;
                foreach (Wall wall in reusedWalls) DisallowWallJoins(wall);
                foreach ((Wall wall, int floorNumber, _, _) in reusedWallHeights)
                {
                    writer.Apply(wall, code, WallLengthMeters(wall), unit, corpus, floorNumber, underground);
                }

                int removed = DeleteWalls(document, staleWalls);
                if (removed > 0) messages.Add("Предыдущие стены периметра по контуру ГНС заменены (удалено: " + removed + ").");

                WallType? wallType = TepDemoTypes.GetOrCreateWallType(document, settings, code, messages);
                if (wallType is null)
                {
                    transaction.RollBack();
                    return new TepContourDemoResult(
                        messages, "В документе нет типа стены — проверочные стены по контуру ГНС не из чего создать.");
                }

                int retyped = RetypeWalls(reusedWalls, wallType.Id);
                if (retyped > 0)
                {
                    messages.Add("Проверочные стены периметра " + partName + " переведены на тип «"
                                 + code.TypeName + "»: " + retyped + ".");
                    TepDemoTypes.DeleteUnusedTypes(document, messages);
                }

                int resized = ApplyWallHeights(reusedWallHeights.Select(item => (item.Wall, item.HeightFeet)).ToList());
                if (resized > 0)
                {
                    messages.Add("Высота стен периметра по контуру ГНС приведена к высоте этажа: " + resized + ".");
                }

                var failedCurves = 0;
                foreach ((TepFloorContour contour, TepActiveLevelPlacement placement) in toCreate)
                {
                    Level level = placement.Level;

                    // Кривые контура ГНС (метры → футы, плоскость уровня) проходят ту же чистку, что и
                    // контуры плит КР: коллинеарные участки склеиваются, тесселяция дуг упрощается —
                    // иначе проверочная стена дробится на сотни микро-участков.
                    List<Curve> curves = ReadContourCurves(contour.OuterContours, level);
                    if (curves.Count == 0)
                    {
                        messages.Add("Этаж " + FloorNumberParser.Format(contour.FloorNumber)
                                     + ": не удалось прочитать контур ГНС — стена не построена.");
                        continue;
                    }

                    double heightMeters = wallHeightsMeters[contour.FloorNumber];
                    double offsetFeet = placement.OffsetMeters * FeetPerMeter;
                    List<Wall> walls = CreateWalls(
                        document, curves, wallType.Id, level, marker, markPrefix, ContourKey(contour.FloorNumber),
                        heightMeters, offsetFeet, code, unit, surfaceArea: false, contour.FloorNumber, underground, corpus,
                        writer, out int failed);
                    foreach (Wall wall in walls) workset.Apply(wall);
                    createdWalls.AddRange(walls);
                    failedCurves += failed;
                    if (walls.Count == 0)
                    {
                        messages.Add("Этаж " + FloorNumberParser.Format(contour.FloorNumber)
                                     + ": Revit не принял ни одного участка контура ГНС — стена не построена.");
                        continue;
                    }

                    createdFloorCount++;
                }

                TransactionStatus status = transaction.Commit();

                // Статус фиксации проверяется обязательно: при failure-обработке Revit может откатить
                // транзакцию, не выбрасывая исключение (Commit возвращает RolledBack). Id откатанных
                // стен отдавать нельзя — иначе «Показать контур» выделял бы несуществующие стены.
                if (status != TransactionStatus.Committed)
                {
                    return new TepContourDemoResult(
                        messages,
                        "Проверочные стены периметра " + partName + " по контуру ГНС не построены: "
                        + "Revit откатил транзакцию построения (" + status + ").");
                }

                int lostWalls = CountMissingElements(document, createdWalls);
                if (lostWalls > 0)
                {
                    messages.Add("Revit удалил построенные стены периметра по контуру ГНС (" + lostWalls
                                 + " участков) — в модели их нет.");
                }

                if (createdWalls.Count > 0)
                {
                    double createdLength = createdWalls.Where(wall => IsWallInDocument(document, wall)).Sum(WallLengthMeters);
                    messages.Add("Построены проверочные стены периметра " + partName + " по контуру ГНС: этажей "
                                 + createdFloorCount.ToString(CultureInfo.InvariantCulture) + ", участков "
                                 + createdWalls.Count.ToString(CultureInfo.InvariantCulture)
                                 + "; суммарная длина: " + TepValueText.Number(createdLength) + " м.");
                }

                if (failedCurves > 0)
                {
                    messages.Add("Не удалось построить участков контура ГНС: " + failedCurves
                                 + " — длина проверочного периметра неполная.");
                }
            }
            catch (Exception exception)
            {
                try
                {
                    if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
                }
                catch (Exception)
                {
                    // Транзакция уже отменена/закрыта — исходная ошибка важнее.
                }

                return new TepContourDemoResult(
                    messages,
                    "Не удалось построить проверочные стены периметра " + partName + " по контуру ГНС: "
                    + exception.Message);
            }
        }
        else if (reusedWalls.Count > 0)
        {
            messages.Add("Проверочные стены периметра " + partName + " по контуру ГНС уже построены плагином: участков "
                         + reusedWalls.Count + ".");
        }

        // Стены для выделения: переиспользованные и успешно созданные; удалённые Revit'ом не отдаём.
        var resultIds = new List<long>(reusedWalls.Count + createdWalls.Count);
        foreach (Wall wall in reusedWalls) AddExistingWallId(document, wall, resultIds);
        foreach (Wall wall in createdWalls) AddExistingWallId(document, wall, resultIds);

        if (resultIds.Count == 0)
        {
            return new TepContourDemoResult(
                messages,
                "Ни по одному этажу не удалось построить проверочную стену по контуру ГНС — периметр "
                + partName + " не показан.");
        }

        if (floorsWithoutHeight.Count > 0)
        {
            messages.Add("Этажи без следующего уровня — стены периметра высотой "
                         + (FallbackWallHeightMeters * 1000).ToString("0", CultureInfo.InvariantCulture) + " мм: "
                         + string.Join(", ", floorsWithoutHeight.Distinct().Select(FloorNumberParser.Format)) + ".");
        }

        return new TepContourDemoResult(resultIds, messages);
    }

    /// <summary>Удаляет построенные плагином стены периметра НЧ и ПЧ из активного документа.</summary>
    /// <param name="document">Активный документ.</param>
    /// <returns>Пояснение, сколько стен удалено, или ошибка.</returns>
    public TepPlinthPerimeterResult RemoveAll(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (document.IsReadOnly)
        {
            return new TepPlinthPerimeterResult(error: "Активный документ открыт только для чтения — удалять нечего.");
        }

        List<Wall> walls = FindPerimeterWalls(document, CommentsMarker);
        walls.AddRange(FindPerimeterWalls(document, UndergroundCommentsMarker));

        // Стены контурного метода периметров (позиции 6/7 по контуру ГНС) и стены площади поверхности
        // НЧ (позиция 12, плитный метод) — тоже проверочные стены плагина: «Удалить построенные
        // элементы» убирает все наборы.
        walls.AddRange(FindPerimeterWalls(document, ContourCommentsMarker));
        walls.AddRange(FindPerimeterWalls(document, ContourUndergroundCommentsMarker));
        walls.AddRange(FindPerimeterWalls(document, SurfaceCommentsMarker));
        if (walls.Count == 0)
        {
            return new TepPlinthPerimeterResult(messages: new[] { "Стен периметра НЧ и ПЧ в документе нет." });
        }

        using var transaction = new Transaction(document, "ТЭП: удаление стен периметра");
        try
        {
            transaction.Start();

            // Удаление стен периметра тоже идёт через failure-препроцессор: у проверочных стен бывают
            // объединения с другими стенами, и ошибки их сохранения иначе откатывают транзакцию.
            FailureHandlingOptions failureOptions = transaction.GetFailureHandlingOptions();
            failureOptions.SetFailuresPreprocessor(new TepWarningSuppressor());
            failureOptions.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(failureOptions);

            int removed = DeleteWalls(document, walls);
            var messages = new List<string> { "Удалено стен периметра НЧ и ПЧ: " + removed + "." };
            TepDemoTypes.DeleteUnusedTypes(document, messages);
            TransactionStatus status = transaction.Commit();
            if (status != TransactionStatus.Committed)
            {
                return new TepPlinthPerimeterResult(
                    error: "Не удалось удалить стены периметра: Revit откатил транзакцию (" + status + ").");
            }

            return new TepPlinthPerimeterResult(messages: messages);
        }
        catch (Exception exception)
        {
            try
            {
                if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
            }
            catch (Exception)
            {
                // см. выше
            }

            return new TepPlinthPerimeterResult(error: "Не удалось удалить стены периметра: " + exception.Message);
        }
    }

    /// <summary>
    ///     Плиты КР по каждому надземному уровню: из нескольких плит уровня берётся плита этажа
    ///     (наибольшая и присоединённые к ней соседние плиты той же отметки верха). Этажи берутся из
    ///     уровней и из параметра этажа элементов: у уровней с именами вида «13 Этаж_+48.900» номер
    ///     может не разбираться, а параметр этажа у плит заполнен всегда.
    /// </summary>
    private static IReadOnlyList<TepSlabPlate> SelectPlates(TepModelSnapshot snapshot, TepSettings settings)
    {
        var floors = new SortedSet<int>();
        foreach (TepLevelInfo level in snapshot.Levels)
        {
            int? number = level.FloorNumber ?? FloorNumberParser.ParseLevelName(level.Name);
            if (number is > 0) floors.Add(number.Value);
        }

        foreach (TepElementRecord element in snapshot.Elements)
        {
            if (element.FloorNumber is > 0) floors.Add(element.FloorNumber.Value);
        }

        return floors.Count == 0
            ? Array.Empty<TepSlabPlate>()
            : TepSlabPlateSelector.Select(snapshot, settings, floors.ToList());
    }

    /// <summary>
    ///     Плита КР уровня ПЧ: этажи берутся из уровней (номера меньше нуля) и из параметра этажа
    ///     элементов (уровни связей могут быть без номера). Уровень ПЧ — -1, иначе ближайший к нулю
    ///     подземный этаж, у которого есть плита КР: периметр ПЧ — периметр плиты этого уровня.
    /// </summary>
    /// <remarks>
    ///     Core-аналогичный выбор есть в <c>TepContourSupport.UndergroundLevelPlate</c>, но он работает
    ///     по этажам контуров Core; здесь нужны уровни и параметр этажа активного документа, по которым
    ///     затем строится стена, поэтому выбор повторён осознанно.
    /// </remarks>
    private static IReadOnlyList<TepSlabPlate> SelectUndergroundPlate(TepModelSnapshot snapshot, TepSettings settings)
    {
        var floors = new SortedSet<int>();
        foreach (TepLevelInfo level in snapshot.Levels)
        {
            int? number = level.FloorNumber ?? FloorNumberParser.ParseLevelName(level.Name);
            if (number is < 0) floors.Add(number.Value);
        }

        foreach (TepElementRecord element in snapshot.Elements)
        {
            if (element.FloorNumber is < 0) floors.Add(element.FloorNumber.Value);
        }

        if (floors.Count == 0) return Array.Empty<TepSlabPlate>();

        IReadOnlyList<TepSlabPlate> plates = TepSlabPlateSelector.Select(snapshot, settings, floors.ToList());
        TepSlabPlate? levelPlate = plates.FirstOrDefault(plate => plate.FloorNumber == -1)
                                   ?? plates.OrderByDescending(plate => plate.FloorNumber).FirstOrDefault();
        return levelPlate is null ? Array.Empty<TepSlabPlate>() : new[] { levelPlate };
    }

    /// <summary>
    ///     Сообщение о приблизительном размещении проверочной стены: уровня этажа в активном документе
    ///     нет, стена поставлена на ближайший уровень со смещением (плита ПЧ из связи при модели АР).
    /// </summary>
    private static string ApproximateMessage(int floorNumber, TepActiveLevelPlacement placement) =>
        "Этаж " + FloorNumberParser.Format(floorNumber)
        + ": в активном документе нет уровня с этим номером — проверочная стена поставлена на уровне «"
        + placement.Level.Name + "» со смещением " + TepValueText.Number(placement.OffsetMeters) + " м.";

    /// <summary>Живая плита в активном документе (плита снимка взята из активного документа).</summary>
    private static Floor? FindLiveSlab(Document document, TepModelSnapshot snapshot, TepSlabPlateMember member)
    {
        TepDocumentInfo? active = snapshot.Documents.FirstOrDefault(item => !item.IsLinked);
        if (active is null) return null;
        if (!string.Equals(active.Key, member.DocumentKey, StringComparison.Ordinal)) return null;
        if (member.ElementId <= 0) return null;

        try
        {
            return document.GetElement(member.ElementId.ToElementId()) as Floor;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Кривые внешнего контура плиты: у живой плиты — внешние петли верхней грани (с переносом на
    ///     уровень стены), у плиты из связи — контур в плане из снимка.
    /// </summary>
    private static List<Curve> ResolveCurves(
        Document document,
        TepModelSnapshot snapshot,
        TepSlabPlateMember member,
        Level level,
        out string source,
        out string? note)
    {
        source = "плита КР";
        note = null;

        Floor? liveSlab = FindLiveSlab(document, snapshot, member);
        if (liveSlab is not null)
        {
            List<Curve> curves = ReadOuterLoopCurves(liveSlab, level, out bool geometryFailed);
            if (curves.Count > 0) return curves;
            if (geometryFailed) note = "геометрия плиты не прочитана, периметр по контуру в плане";
        }
        else
        {
            source = "контур плиты из связи";
            note = "плита из связи, периметр по контуру в плане (полилиния)";
        }

        return ReadFootprintCurves(member.Footprint, level);
    }

    /// <summary>
    ///     Внешние петли верхней грани плиты. У верхней грани с нормалью вверх внешняя петля обходится
    ///     против часовой стрелки (положительная площадь), отверстия — по часовой; поэтому отверстия в
    ///     стену не превращаются.
    /// </summary>
    private static List<Curve> ReadOuterLoopCurves(Floor slab, Level level, out bool geometryFailed)
    {
        geometryFailed = false;
        var result = new List<Curve>();

        IList<Reference> topFaces;
        try
        {
            topFaces = HostObjectUtils.GetTopFaces(slab);
        }
        catch (Exception)
        {
            geometryFailed = true;
            return result;
        }

        PlanarFace? face = null;
        var bestArea = -1.0;
        foreach (Reference reference in topFaces)
        {
            PlanarFace? candidate;
            try
            {
                candidate = slab.GetGeometryObjectFromReference(reference) as PlanarFace;
            }
            catch (Exception)
            {
                continue;
            }

            if (candidate is null || candidate.FaceNormal.Z <= 0.5) continue;
            if (candidate.Area <= bestArea) continue;
            face = candidate;
            bestArea = candidate.Area;
        }

        if (face is null)
        {
            geometryFailed = true;
            return result;
        }

        foreach (EdgeArray edgeArray in face.EdgeLoops)
        {
            var loopCurves = new List<Curve>();
            var points = new List<XYZ>();
            foreach (Edge edge in edgeArray)
            {
                Curve? curve;
                try
                {
                    curve = edge.AsCurve();
                }
                catch (Exception)
                {
                    continue;
                }

                if (curve is null) continue;
                loopCurves.Add(PlaceOnLevel(curve, level));
                IList<XYZ> tessellated;
                try
                {
                    tessellated = curve.Tessellate();
                }
                catch (Exception)
                {
                    tessellated = new List<XYZ>();
                }

                foreach (XYZ point in tessellated)
                {
                    if (points.Count == 0 || points[points.Count - 1].DistanceTo(point) > PointToleranceFeet) points.Add(point);
                }
            }

            if (loopCurves.Count == 0) continue;

            // Склейка коллинеарных отрезков: грань плиты отдаёт много лишних рёбер (вершины на прямых,
            // короткие участки), из-за которых проверочная стена дробится на десятки кусков. Периметр
            // при этом не меняется — объединённый отрезок равен сумме своих частей.
            if (SignedArea(points) > 0) result.AddRange(SimplifyCurves(loopCurves));
        }

        return result;
    }

    /// <summary>
    ///     Убирает лишние вершины контура: соседние коллинеарные прямые отрезки объединяет в один,
    ///     вырожденные участки выбрасывает. Дуги и настоящие изломы не трогает — форма и длина
    ///     контура не меняются.
    /// </summary>
    private static List<Curve> SimplifyCurves(IReadOnlyList<Curve> curves)
    {
        var toleranceFeet = SegmentToleranceMeters * FeetPerMeter;
        var result = new List<Curve>(curves.Count);
        foreach (Curve curve in curves)
        {
            double length;
            try
            {
                length = curve.Length;
            }
            catch (Exception)
            {
                continue;
            }

            if (length <= toleranceFeet) continue;

            if (result.Count > 0
                && curve is Line line
                && result[result.Count - 1] is Line previous
                && TryMergeCollinear(previous, line, toleranceFeet, out Line? merged))
            {
                result[result.Count - 1] = merged!;
                continue;
            }

            result.Add(curve);
        }

        // Контур замкнут: последний и первый отрезки тоже могут быть коллинеарны.
        while (result.Count > 2
               && result[0] is Line first
               && result[result.Count - 1] is Line last
               && TryMergeCollinear(last, first, toleranceFeet, out Line? closed))
        {
            result.RemoveAt(result.Count - 1);
            result[0] = closed!;
        }

        return result;
    }

    /// <summary>
    ///     Объединяет два стыкующихся отрезка в один, если они лежат на одной прямой и продолжают друг
    ///     друга. Стыковка проверяется по любому из концов (ориентация кривой из петли грани не задана).
    /// </summary>
    private static bool TryMergeCollinear(Line first, Line second, double toleranceFeet, out Line? merged)
    {
        merged = null;
        XYZ firstStart = first.GetEndPoint(0);
        XYZ firstEnd = first.GetEndPoint(1);
        XYZ secondStart = second.GetEndPoint(0);
        XYZ secondEnd = second.GetEndPoint(1);

        XYZ start;
        XYZ middle;
        XYZ end;
        if (firstEnd.DistanceTo(secondStart) <= toleranceFeet)
        {
            start = firstStart;
            middle = firstEnd;
            end = secondEnd;
        }
        else if (firstEnd.DistanceTo(secondEnd) <= toleranceFeet)
        {
            start = firstStart;
            middle = firstEnd;
            end = secondStart;
        }
        else if (firstStart.DistanceTo(secondStart) <= toleranceFeet)
        {
            start = firstEnd;
            middle = firstStart;
            end = secondEnd;
        }
        else if (firstStart.DistanceTo(secondEnd) <= toleranceFeet)
        {
            start = firstEnd;
            middle = firstStart;
            end = secondStart;
        }
        else
        {
            return false;
        }

        XYZ direction1 = middle - start;
        XYZ direction2 = end - middle;
        double length1 = direction1.GetLength();
        double length2 = direction2.GetLength();
        if (length1 <= toleranceFeet || length2 <= toleranceFeet) return false;

        double sine = direction1.CrossProduct(direction2).GetLength() / (length1 * length2);
        if (sine > CollinearSineTolerance) return false;

        // Отрезки должны продолжаться, а не складываться в обратном направлении.
        if (direction1.DotProduct(direction2) <= 0) return false;

        try
        {
            merged = Line.CreateBound(start, end);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Переносит кривую на плоскость уровня, сохраняя дуги (трансляция, а не спрямление).</summary>
    private static Curve PlaceOnLevel(Curve curve, Level level)
    {
        try
        {
            double delta = level.Elevation - curve.GetEndPoint(0).Z;
            if (Math.Abs(delta) < 1e-6) return curve;
            return curve.CreateTransformed(Transform.CreateTranslation(new XYZ(0, 0, delta)));
        }
        catch (Exception)
        {
            return curve;
        }
    }

    private static double SignedArea(IReadOnlyList<XYZ> points)
    {
        if (points.Count < 3) return 0;
        var area = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            XYZ current = points[index];
            XYZ next = points[(index + 1) % points.Count];
            area += current.X * next.Y - next.X * current.Y;
        }

        return area / 2.0;
    }

    /// <summary>
    ///     Кривые контура в плане из снимка модели (метры → футы, плоскость уровня). Контур в снимке
    ///     может быть тесселированной полилинией (дуги разбиты на короткие хорды) — перед построением
    ///     стен он упрощается, чтобы проверочная стена не дробилась на десятки мелких участков.
    /// </summary>
    private static List<Curve> ReadFootprintCurves(IReadOnlyList<TepPoint2>? footprint, Level level)
    {
        var result = new List<Curve>();
        if (footprint is null || footprint.Count < 3) return result;

        IReadOnlyList<TepPoint2> simplified = TepPolygonSimplify.Simplify(footprint, FootprintSimplifyToleranceMeters);
        var points = new List<XYZ>(simplified.Count);
        foreach (TepPoint2 point in simplified)
        {
            var xyz = new XYZ(point.X * FeetPerMeter, point.Y * FeetPerMeter, level.Elevation);
            if (points.Count == 0 || points[points.Count - 1].DistanceTo(xyz) > PointToleranceFeet) points.Add(xyz);
        }

        if (points.Count > 2 && points[0].DistanceTo(points[points.Count - 1]) <= PointToleranceFeet) points.RemoveAt(points.Count - 1);
        if (points.Count < 3) return result;

        for (var index = 0; index < points.Count; index++)
        {
            XYZ start = points[index];
            XYZ end = points[(index + 1) % points.Count];
            if (start.DistanceTo(end) <= PointToleranceFeet) continue;
            try
            {
                result.Add(Line.CreateBound(start, end));
            }
            catch (Exception)
            {
                // Вырожденный участок контура — пропускаем, остальные строятся.
            }
        }

        return SimplifyCurves(result);
    }

    /// <summary>Имя уровня этажа в снимке по номеру этажа; <see langword="null" /> — этажа в уровнях снимка нет.</summary>
    private static string? LevelNameOf(TepModelSnapshot snapshot, int floorNumber)
    {
        foreach (TepLevelInfo level in snapshot.Levels)
        {
            int? number = level.FloorNumber ?? FloorNumberParser.ParseLevelName(level.Name);
            if (number == floorNumber) return level.Name;
        }

        return null;
    }

    /// <summary>
    ///     Ключ «Марки» стен по контуру ГНС: «ГНС:&lt;этаж&gt;». Префикс «ГНС:» отделяет набор стен
    ///     контурного метода от стен по плитам КР, у которых ключ — «этаж:id плиты».
    /// </summary>
    private static string ContourKey(int floorNumber) => "ГНС:" + FloorNumberParser.Format(floorNumber);

    /// <summary>
    ///     Высота этажа, м: расстояние между уровнем этажа и следующим уровнем Revit.
    ///     <see langword="null" /> — следующего уровня нет (верхний этаж), нужна резервная высота.
    /// </summary>
    private static double? FloorHeightMeters(TepFloorMap floors, int floorNumber)
    {
        if (floors.Find(floorNumber)?.ElevationMeters is double current
            && floors.GetNextElevation(floorNumber) is double next
            && next > current)
        {
            return next - current;
        }

        return null;
    }

    /// <summary>Стена ещё есть в документе (Revit мог удалить её при фиксации транзакции).</summary>
    private static bool IsWallInDocument(Document document, Wall wall)
    {
        try
        {
            return document.GetElement(wall.Id) is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Добавляет id стены в список, если стена осталась в документе после фиксации.</summary>
    private static void AddExistingWallId(Document document, Wall wall, List<long> ids)
    {
        if (IsWallInDocument(document, wall)) ids.Add(wall.Id.ToLong());
    }

    /// <summary>
    ///     Кривые внешних контуров объединённой плиты (метры → футы, плоскость уровня): каждый контур —
    ///     замкнутая полилиния, вырожденные участки пропускаются.
    /// </summary>
    private static List<Curve> ReadContourCurves(IReadOnlyList<IReadOnlyList<TepPoint2>> contours, Level level)
    {
        var result = new List<Curve>();
        foreach (IReadOnlyList<TepPoint2> contour in contours) result.AddRange(ReadFootprintCurves(contour, level));
        return result;
    }

    /// <summary>
    ///     Создаёт стены по кривым контура высотой этажа; неудачные участки считает, но не роняет прогон.
    ///     После создания у стены запрещаются объединения (join): проверочная стена должна быть
    ///     самостоятельной — её длина равна длине участка контура, а Revit иначе не может сохранить
    ///     часть соединений и откатывает транзакцию. «Марка» каждый раз уникальная (ключ плиты + номер
    ///     участка): Revit предупреждает о повторяющихся значениях «Марка» и при подавленных диалогах
    ///     разрешает предупреждение удалением созданных стен — тогда в модели не остаётся проверочных
    ///     стен и «Показать контур в модели» их не находит.
    /// </summary>
    /// <param name="offsetFeet">
    ///     Смещение стены от плоскости уровня, футы: ноль при точном уровне этажа, разница отметок —
    ///     когда стена ставится на ближайший уровень (плита из связи).
    /// </param>
    private static List<Wall> CreateWalls(
        Document document,
        IReadOnlyList<Curve> curves,
        ElementId wallTypeId,
        Level level,
        string commentsMarker,
        string markPrefix,
        string plateKey,
        double heightMeters,
        double offsetFeet,
        TepCheckElementCode code,
        TepUnit unit,
        bool surfaceArea,
        int floorNumber,
        bool underground,
        string? corpus,
        TepCheckElementWriter writer,
        out int failedCurves)
    {
        var walls = new List<Wall>(curves.Count);
        failedCurves = 0;
        var segment = 0;
        double heightFeet = heightMeters * FeetPerMeter;
        foreach (Curve curve in curves)
        {
            try
            {
                Wall wall = Wall.Create(document, curve, wallTypeId, level.Id, heightFeet, offsetFeet, false, false);
                DisallowWallJoins(wall);
                double lengthMeters = TepUnits.ToMeters(curve.Length);
                writer.Apply(
                    wall, code, surfaceArea ? lengthMeters * heightMeters : lengthMeters, unit, corpus, floorNumber, underground);
                wall.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.Set(commentsMarker);
                segment++;
                wall.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.Set(
                    TepPerimeterWallMark.Format(markPrefix, plateKey, segment));
                walls.Add(wall);
            }
            catch (Exception)
            {
                failedCurves++;
            }
        }

        return walls;
    }

    /// <summary>
    ///     Запрещает объединение (join) проверочной стены с другими стенами на обоих концах.
    /// </summary>
    /// <remarks>
    ///     Проверочные стены толщиной 1 мм ложатся по контуру плиты КР и автоматически объединяются
    ///     друг с другом и с существующими стенами модели. Revit не может сохранить часть таких
    ///     соединений и на <c>Transaction.Commit()</c> выдаёт ошибку «Не удалось сохранить элементы
    ///     присоединенными» — транзакция откатывается (RolledBack), и проверочных стен в модели не
    ///     остаётся. Отсоединённая стена сохраняет свою длину, равную длине участка контура, поэтому
    ///     периметр и объёмы считаются по ней. Каждый конец отсоединяется отдельно: сбой на одном конце
    ///     (например, стена уже удалена) не должен мешать построению участка.
    /// </remarks>
    private static void DisallowWallJoins(Wall wall)
    {
        try
        {
            WallUtils.DisallowWallJoinAtEnd(wall, 0);
        }
        catch (Exception)
        {
            // Начало стены не отсоединилось — второй конец всё равно пробуем.
        }

        try
        {
            WallUtils.DisallowWallJoinAtEnd(wall, 1);
        }
        catch (Exception)
        {
            // Конец стены не отсоединился — wall join снимет failure-препроцессор при фиксации.
        }
    }

    /// <summary>
    ///     Переводит переиспользуемые стены периметра на проверочный тип «ТЭП» (стены прошлых прогонов
    ///     могли быть на прежнем типе «ТЭП_Периметр_НЧ»). Возвращает число переведённых стен.
    /// </summary>
    private static int RetypeWalls(IReadOnlyList<Wall> walls, ElementId typeId)
    {
        var retyped = 0;
        foreach (Wall wall in walls)
        {
            try
            {
                if (wall.GetTypeId() == typeId) continue;
                if (wall.ChangeTypeId(typeId) is not null) retyped++;
            }
            catch (Exception)
            {
                // Стену не удалось перевести на тип — длина всё равно переиспользуется.
            }
        }

        return retyped;
    }

    /// <summary>
    ///     Высота переиспользуемой стены из параметра «Высота» (неприсоединённая стена), футы;
    ///     у стены с присоединённой вершиной параметр недоступен.
    /// </summary>
    private static double? ReadWallHeightFeet(Wall wall)
    {
        try
        {
            Parameter? parameter = wall.FindParameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM);
            if (parameter is null || !parameter.HasValue || parameter.StorageType != StorageType.Double) return null;
            return parameter.AsDouble();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Высота переиспользуемой стены отличается от высоты этажа больше чем на 1 мм.</summary>
    private static bool HasDifferentHeight(Wall wall, double heightFeet) =>
        ReadWallHeightFeet(wall) is not double currentHeight
        || Math.Abs(currentHeight - heightFeet) > HeightToleranceFeet;

    /// <summary>
    ///     Приводит высоту переиспользуемых стен к высоте этажа. Возвращает число изменённых стен;
    ///     стены, высоту которых изменить нельзя, пропускаются.
    /// </summary>
    private static int ApplyWallHeights(IReadOnlyList<(Wall Wall, double HeightFeet)> targets)
    {
        var resized = 0;
        foreach ((Wall wall, double heightFeet) in targets)
        {
            if (!HasDifferentHeight(wall, heightFeet)) continue;

            try
            {
                Parameter? parameter = wall.FindParameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM);
                if (parameter is null || parameter.IsReadOnly) continue;
                parameter.Set(heightFeet);
                resized++;
            }
            catch (Exception)
            {
                // Стену нельзя изменить (например, вершина присоединена) — периметр всё равно переиспользуется.
            }
        }

        return resized;
    }

    /// <summary>Стены периметра, построенные плагином (по пометке в «Комментариях»).</summary>
    private static List<Wall> FindPerimeterWalls(Document document, string commentsMarker)
    {
        try
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(Wall))
                .Cast<Wall>()
                .Where(wall => IsPerimeterWall(wall, commentsMarker))
                .ToList();
        }
        catch (Exception)
        {
            return new List<Wall>();
        }
    }

    private static bool IsPerimeterWall(Wall wall, string commentsMarker)
    {
        try
        {
            Parameter? comments = wall.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            return comments is not null
                   && comments.StorageType == StorageType.String
                   && string.Equals(comments.AsString(), commentsMarker, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Сколько элементов из списка не осталось в документе (Revit удалил их после фиксации).</summary>
    private static int CountMissingElements(Document document, IReadOnlyList<Wall> walls)
    {
        var missing = 0;
        foreach (Wall wall in walls)
        {
            try
            {
                if (document.GetElement(wall.Id) is null) missing++;
            }
            catch (Exception)
            {
                missing++;
            }
        }

        return missing;
    }

    /// <summary>
    ///     Убирает измерения, все стены которых Revit удалил после фиксации: длина такого этажа
    ///     неизвестна (стен в модели нет). Возвращает число убранных измерений.
    /// </summary>
    private static int DropMeasuresWithoutWalls(Document document, List<TepPlinthPerimeterMeasure> measures)
    {
        var dropped = 0;
        for (int index = measures.Count - 1; index >= 0; index--)
        {
            TepPlinthPerimeterMeasure measure = measures[index];
            if (measure.CreatedElementIds.Count == 0) continue;

            var hasWall = false;
            foreach (long elementId in measure.CreatedElementIds)
            {
                try
                {
                    if (document.GetElement(elementId.ToElementId()) is not null)
                    {
                        hasWall = true;
                        break;
                    }
                }
                catch (Exception)
                {
                    // id не разрешился — считаем стену отсутствующей.
                }
            }

            if (hasWall) continue;
            measures.RemoveAt(index);
            dropped++;
        }

        return dropped;
    }

    private static string? ReadWallMark(Wall wall)
    {
        try
        {
            return wall.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string BuildWallMarkKey(int floorNumber, long slabElementId) =>
        floorNumber.ToString(CultureInfo.InvariantCulture) + ":" + slabElementId.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    ///     Ключ плиты в «Марке» стен: «этаж:id» для одиночной плиты, «этаж:id1+id2+…» — для объединённой.
    /// </summary>
    private static string BuildPlateKey(TepSlabPlate plate) =>
        plate.IsMerged
            ? plate.FloorNumber.ToString(CultureInfo.InvariantCulture)
              + ":" + string.Join("+", plate.Members.Select(member => member.ElementId.ToString(CultureInfo.InvariantCulture)))
            : BuildWallMarkKey(plate.FloorNumber, plate.Anchor.ElementId);

    /// <summary>
    ///     Расчётная величина проверочной стены, м или м²: у стены периметра — её длина, у стены площади
    ///     поверхности НЧ (позиция 12) — длина × высота этажа, то есть вклад участка в площадь поверхности.
    /// </summary>
    private static double CheckValueMeters(Wall wall, double heightMeters, bool surfaceArea) =>
        surfaceArea ? WallLengthMeters(wall) * heightMeters : WallLengthMeters(wall);

    /// <summary>Длина проверочной стены, м: параметр длины, а при его отсутствии — длина осевой линии.</summary>
    /// <param name="wall">Проверочная стена периметра.</param>
    public static double WallLengthMeters(Wall wall)
    {
        try
        {
            Parameter? length = wall.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH);
            if (length is not null && length.HasValue) return TepUnits.ToMeters(length.AsDouble());
        }
        catch (Exception)
        {
            // У профильной стены параметр может отсутствовать — берём длину осевой линии.
        }

        try
        {
            if (wall.Location is LocationCurve location && location.Curve is not null)
                return TepUnits.ToMeters(location.Curve.Length);
        }
        catch (Exception)
        {
            // Длина не прочиталась — участок не учитывается.
        }

        return 0;
    }

    /// <summary>
    ///     Удаляет стены периметра: одним вызовом <see cref="Document.Delete(System.Collections.Generic.ICollection{ElementId})" />
    ///     (удаление по одному элементу в большой модели занимает десятки секунд), при ошибке — по одной.
    /// </summary>
    private static int DeleteWalls(Document document, IReadOnlyList<Wall> walls)
    {
        if (walls.Count == 0) return 0;

        var ids = new List<ElementId>(walls.Count);
        foreach (Wall wall in walls)
        {
            try
            {
                ids.Add(wall.Id);
            }
            catch (Exception)
            {
                // Стена уже удалена — её id не нужен.
            }
        }

        if (ids.Count == 0) return 0;

        try
        {
            return document.Delete(ids).Count;
        }
        catch (Exception)
        {
            // Массовое удаление не прошло — удаляем по одной, как раньше.
        }

        var removed = 0;
        foreach (ElementId id in ids)
        {
            try
            {
                document.Delete(id);
                removed++;
            }
            catch (Exception)
            {
                // Стена уже удалена пользователем — не повод падать.
            }
        }

        return removed;
    }

    private static TepPlinthPerimeterMeasure CreateMeasure(
        TepSlabPlate plate,
        Level level,
        double lengthMeters,
        IReadOnlyList<long> createdElementIds,
        string source,
        string? note) =>
        new(
            plate.Anchor.DocumentKey,
            plate.Members.Select(member => member.ElementId).ToList(),
            plate.FloorNumber,
            level.Name,
            plate.AreaSquareMeters,
            lengthMeters,
            createdElementIds,
            source,
            string.IsNullOrWhiteSpace(note) ? null : note,
            plate.Anchor.Corpus);

    private static List<Wall> AddToList(List<Wall> list, Wall wall)
    {
        list.Add(wall);
        return list;
    }
}
