using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Structure;
using BimContour.Revit.Cutoff.Core.Planning;
using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Cutoff.Models;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Источники и запись отсечек: объёмы помещений по этажам, фасадные стены связи по этажам,
///     создание экземпляров на этаже одной транзакцией, удаление прежних отсечек и приведение
///     результата к типизированным строкам для интерфейса.
/// </summary>
internal static partial class CutoffFramingCore
{
    /// <summary>Кэш контекста документа на один прогон: стены, витражи, колонны и уровни.</summary>
    internal sealed class CutoffContext
    {
        /// <summary>Глухие (не витражные) стены — опоры вертикальных отрезков.</summary>
        public List<Wall> OpaqueWalls { get; } = new();

        /// <summary>Фасадные (витражные) стены текущего документа и загруженных связей.</summary>
        public List<FacadeWallSpec> CurtainWalls { get; } = new();

        /// <summary>Несущие колонки документа.</summary>
        public List<Element> Columns { get; } = new();

        /// <summary>Уровни документа по возрастанию отметки.</summary>
        public List<Level> Levels { get; } = new();

        /// <summary>Собирает контекст документа один раз на прогон.</summary>
        /// <param name="doc">Документ модели.</param>
        /// <param name="messages">Сообщения операции: пополняются выгруженными связями и счётчиком исключённых внутренних витражей.</param>
        /// <param name="exteriorFacadesOnly">
        ///     Считать фасадами только наружные стены/витражи: у внутренней перегородки помещения есть
        ///     с обеих сторон, отсечки по ней не строятся. Помещения из «Исключаемых помещений» при
        ///     пробе не учитываются.
        /// </param>
        /// <param name="excludedRoomNames">Части имён/назначений помещений из «Исключаемых помещений».</param>
        internal static CutoffContext Collect(Document doc, List<string>? messages = null,
            bool exteriorFacadesOnly = true, IReadOnlyList<string>? excludedFacadeComments = null,
            string? excludedRoomNames = null)
        {
            var context = new CutoffContext();
            var walls = new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>().ToList();
            context.CurtainWalls.AddRange(FacadeWalls(doc, messages, exteriorFacadesOnly, excludedFacadeComments,
                SplitExcludedRoomNames(excludedRoomNames ?? string.Empty)));
            foreach (var wall in walls)
                if (!IsFacadeWall(doc, wall))
                    context.OpaqueWalls.Add(wall);
            context.Columns.AddRange(new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WhereElementIsNotElementType()
                .ToElements());
            context.Levels.AddRange(DocumentLevels(doc));
            return context;
        }
    }

    /// <summary>Этаж внутренней отсечки: объёмы помещений с одинаковым низом (корзина 10 мм).</summary>
    internal sealed class InternalFloor
    {
        /// <summary>Отметка низа объёмов этажа, мм.</summary>
        public double BottomZMm;

        /// <summary>Объёмы-источники этажа.</summary>
        public List<Element> Sources = new();

        /// <summary>Id объёмов-источников этажа.</summary>
        public List<long> SourceIds = new();

        /// <summary>Уровни помещений этажа (id), по которым работает фильтр этажей.</summary>
        public List<long> LevelIds = new();

        /// <summary>Имя уровня помещения (первое найденное), для отчёта.</summary>
        public string LevelName = string.Empty;
    }

    /// <summary>Этаж внешней отсечки: витражи с общим уровнем (или общим низом, если уровня рядом нет).</summary>
    internal sealed class ExternalFloor
    {
        /// <summary>Отметка этажа, мм: отметка уровня, а если уровня рядом нет — низ витражей.</summary>
        public double BottomZMm;

        /// <summary>Id ближайшего к низу уровня; 0 — уровня в допуске ±1000 мм нет.</summary>
        public long LevelId;

        /// <summary>Имя ближайшего уровня, для отчёта.</summary>
        public string LevelName = string.Empty;

        /// <summary>Витражные элементы этажа с построенными контурами.</summary>
        public List<FacadeSourceSpec> Sources = new();

        /// <summary>Id витражей этажа (у элементов связи синтетические отрицательные).</summary>
        public List<long> SourceIds = new();
    }

    /// <summary>Витраж-источник внешней отсечки: элемент, его габарит и оси контура в координатах проекта.</summary>
    internal sealed class FacadeSourceSpec
    {
        /// <summary>Элемент-источник; ссылка живёт только внутри прогона.</summary>
        public Element? Element;

        /// <summary>Настоящий Id элемента в документе-источнике.</summary>
        public long RealId;

        /// <summary>Id-маркер источника в координатах проекта (у элементов связи — синтетический отрицательный).</summary>
        public long Id;

        /// <summary>Источник — загруженная связь.</summary>
        public bool Linked;

        /// <summary>Имя связи-источника; пусто для текущего документа.</summary>
        public string LinkName = string.Empty;

        public double MinZ;
        public double MaxZ;
        public double MinX;
        public double MaxX;
        public double MinY;
        public double MaxY;

        /// <summary>Оси контура витража, смещённые наружу от здания.</summary>
        public List<Segment> Contour = new();

        /// <summary>Отступ контура внутрь витража, футы: нижняя ось поднимается, верхняя опускается.</summary>
        public double InsideOffsetFt;

        /// <summary>Как построен контур: «face» — по внешней грани, «axis» — по оси элемента.</summary>
        public string ContourMode = string.Empty;

        /// <summary>Внешняя сторона здания определена по помещениям/ориентации стены.</summary>
        public bool OutwardKnown;

        /// <summary>Подпись витража для комментария отсечки: «Id123» или ««Связь»:Id123».</summary>
        public string Label = string.Empty;
    }

    /// <summary>Уровни документа по возрастанию отметки.</summary>
    public static List<Level> DocumentLevels(Document doc)
    {
        return new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .OrderBy(level => level.Elevation)
            .ToList();
    }

    /// <summary>Число предупреждений Revit в документе (для отчёта «до/после»).</summary>
    public static int WarningCount(Document doc) => doc.GetWarnings().Count;

    /// <summary>
    ///     Фасадные стены — контекст поиска граней объёмов: витражи и стены с кодом фасада текущего
    ///     документа плюс загруженных связей. У стен связи id синтетический отрицательный: элемент
    ///     недоступен в своём документе, но id стабилен внутри прогона и служит маркером источника.
    /// </summary>
    private static List<FacadeWallSpec> FacadeWalls(Document doc, List<string>? messages, bool exteriorFacadesOnly,
        IReadOnlyList<string>? excludedFacadeComments = null, IReadOnlyList<string>? excludedRoomNames = null)
    {
        var result = new List<FacadeWallSpec>();
        var excludedInterior = 0;
        var excludedByComment = 0;
        var excluded = excludedFacadeComments ?? Array.Empty<string>();
        var excludedRooms = excludedRoomNames ?? Array.Empty<string>();
        foreach (var wall in new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>().Where(x => IsFacadeWall(doc, x)))
        {
            if (IsExcludedFacadeComment(wall, excluded))
            {
                excludedByComment++;
                continue;
            }
            var curve = (wall.Location as LocationCurve)?.Curve;
            if (curve is null) continue;
            if (exteriorFacadesOnly && !IsExteriorFacadeWall(doc, wall, curve, excludedRooms))
            {
                excludedInterior++;
                continue;
            }
            result.Add(MakeFacadeWall(ElementIdCompat.ToLong(wall.Id), curve.Clone(), false));
        }

        var synthetic = -1L;
        foreach (var link in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
        {
            var linked = link.GetLinkDocument();

            // A link may be unloaded but still open as a separate document (the source looked it up by
            // path): its curtain walls are valid geometric context for the internal cutoff.
            if (linked is null) linked = OpenLinkedDocument(doc, link);
            if (linked is null)
            {
                messages?.Add($"Связь «{link.Name}» не загружена — её витражи не участвуют во внутренней отсечке.");
                continue;
            }

            var transform = link.GetTotalTransform();
            foreach (var wall in new FilteredElementCollector(linked).OfClass(typeof(Wall)).Cast<Wall>().Where(x => IsFacadeWall(linked, x)))
            {
                if (IsExcludedFacadeComment(wall, excluded))
                {
                    excludedByComment++;
                    continue;
                }
                var curve = (wall.Location as LocationCurve)?.Curve;
                if (curve is null) continue;
                var hostCurve = curve.CreateTransformed(transform);
                if (exteriorFacadesOnly && !IsExteriorFacadeWall(doc, wall, hostCurve, excludedRooms))
                {
                    excludedInterior++;
                    continue;
                }
                result.Add(MakeFacadeWall(synthetic--, hostCurve, true));
            }
        }

        if (excludedInterior > 0 && messages is not null)
        {
            messages.Add("Внутренние витражи и стены с кодом фасада, у которых помещения есть с обеих сторон, "
                         + "фасадами не считаются: исключено " + excludedInterior + ".");
        }

        if (excludedByComment > 0 && messages is not null && excluded.Count > 0)
        {
            messages.Add("Фасады с комментарием «" + string.Join("; ", excluded) + "» исключены: "
                         + excludedByComment + " — отсечки по ним не строятся.");
        }

        return result;
    }

    /// <summary>
    ///     Наружный ли фасад: у стены хотя бы на одном высотном пробнике помещение найдено только с
    ///     одной стороны. Если помещения есть с обеих сторон — это внутренняя перегородка/витраж, и
    ///     отсечки по ней не строятся. Пробы выполняются в координатах проекта: ось стены связи уже
    ///     преобразована <see cref="Transform" /> связи, поэтому помещения текущего документа видны и
    ///     для стен связи.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Проба берётся от точки на самой оси стены и по её местной нормали, а не от хорды между
    ///         концами кривой: у сильно изогнутого витража (дуги) хорда уходит внутрь здания на
    ///         стрелку прогиба (у радиуса ~5 м и угле ~80° это ~1,2 м), и обе пробы по разные стороны
    ///         хорды попадают в одно помещение — фасад ошибочно считается внутренним витражом, и
    ///         внутренняя отсечка по дуге не строится. Для прямой разницы нет: середина оси совпадает
    ///         с серединой хорды, касательная — с направлением хорды.
    ///     </para>
    ///     <para>
    ///         Помещения из настройки «Исключаемые помещения» (террасы, эксплуатируемая кровля)
    ///         в пробе не учитываются: они лежат по внешнюю сторону тёплого контура, и витраж между
    ///         офисом и террасой — наружный фасад, а не внутренняя перегородка. Без этого витражи
    ///         на террасах исключались как «внутренние» и отсечка по ним не строилась.
    ///     </para>
    /// </remarks>
    private static bool IsExteriorFacadeWall(Document project, Wall wall, Curve hostCurve,
        IReadOnlyList<string> excludedRoomNames)
    {
        try
        {
            var middle = hostCurve.Evaluate(0.5, true);
            var tangent = hostCurve.ComputeDerivatives(0.5, true).BasisX;
            var dx = tangent.X;
            var dy = tangent.Y;
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (length < 1e-6) return false;

            var nx = -dy / length;
            var ny = dx / length;
            var midX = middle.X;
            var midY = middle.Y;
            var halfWidth = wall.Width > 0 ? wall.Width * 0.5 : 0.0;
            var offset = halfWidth + 1.0; // ~300 мм за гранью стены

            var exteriorEvidence = false;
            foreach (var height in new[] { 1.0, 2.0, 3.0, 4.5 })
            {
                var z = middle.Z + height;
                var first = FacadeProbeRoom(project, new XYZ(midX + nx * offset, midY + ny * offset, z), excludedRoomNames);
                var second = FacadeProbeRoom(project, new XYZ(midX - nx * offset, midY - ny * offset, z), excludedRoomNames);

                // Помещения с обеих сторон — внутренняя стена: она не фасад и не даёт отсечек.
                if (first is not null && second is not null) return false;
                if (first is not null || second is not null) exteriorEvidence = true;
            }

            // Ни одного помещения рядом не нашли: подтверждения «наружная» нет — не считаем фасадом.
            return exteriorEvidence;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Помещение в точке документа; <see langword="null" />, если точки нет или запрос не удался.</summary>
    private static Room? RoomAtPoint(Document doc, XYZ point)
    {
        try
        {
            return doc.GetRoomAtPoint(point);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Помещение для пробы «наружности» фасада: помещение у точки, кроме исключаемых по имени или
    ///     назначению (террасы, эксплуатируемая кровля). Такие помещения лежат по внешнюю сторону
    ///     тёплого контура, поэтому витраж между офисом и террасой — наружный фасад.
    /// </summary>
    private static Room? FacadeProbeRoom(Document doc, XYZ point, IReadOnlyList<string> excludedRoomNames)
    {
        var room = RoomAtPoint(doc, point);
        return room is not null && IsExcludedRoom(room, excludedRoomNames) ? null : room;
    }

    /// <summary>Документ выгруженной связи, уже открытый в Revit (поиск по пути из ссылки, как в источнике).</summary>
    private static Document? OpenLinkedDocument(Document doc, RevitLinkInstance link)
    {
        try
        {
            var reference = ExternalFileUtils.GetExternalFileReference(doc, link.GetTypeId());
            if (reference is null) return null;
            var path = ModelPathUtils.ConvertModelPathToUserVisiblePath(reference.GetAbsolutePath());
            if (string.IsNullOrWhiteSpace(path)) return null;
            return doc.Application.Documents.Cast<Document>().FirstOrDefault(model =>
                !string.IsNullOrWhiteSpace(model.PathName)
                && string.Equals(model.PathName, path, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Объёмы помещений — источники внутренней отсечки: DirectShape категории «Обобщённые модели»
    ///     с ApplicationId плагина или исходного моста. Объём без габаритов (пустышка) пропускается.
    /// </summary>
    /// <param name="doc">Документ модели.</param>
    /// <param name="aboveGroundOnly">Брать только объёмы, поднимающиеся выше нуля.</param>
    public static List<Element> RoomVolumeSources(Document doc, bool aboveGroundOnly)
    {
        var result = new List<Element>();
        foreach (var shape in new FilteredElementCollector(doc).OfClass(typeof(DirectShape)).Cast<DirectShape>())
        {
            if (shape.Category is null) continue;
            if (ElementIdCompat.ToLong(shape.Category.Id) != (long)BuiltInCategory.OST_GenericModel) continue;
            if (!RoomVolumeRules.IsOwnApplicationId(shape.ApplicationId))
            {
                continue;
            }

            var box = shape.get_BoundingBox(null);
            if (box is null) continue;
            if (aboveGroundOnly && box.Max.Z <= 0) continue;
            result.Add(shape);
        }

        return result;
    }

    /// <summary>Id помещения из комментария 3D-объёма («Объем помещения N; RoomId=&lt;id&gt;»); 0 — не найден.</summary>
    public static long RoomIdFromComment(Element volume)
    {
        var parameter = volume.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
        var comment = parameter?.AsString() ?? string.Empty;
        if (comment.Length == 0) return 0;
        var index = comment.IndexOf(CutoffDefaults.RoomIdCommentToken, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return 0;
        index += CutoffDefaults.RoomIdCommentToken.Length;
        var end = comment.IndexOf(';', index);
        if (end < 0) end = comment.Length;
        var text = comment.Substring(index, end - index).Trim();
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var roomId) && roomId > 0 ? roomId : 0;
    }

    /// <summary>Уровень помещения объёма-источника; <see langword="null" /> — помещение/уровень не найдены.</summary>
    private static Level? RoomLevel(Document doc, Element volume)
    {
        var room = RoomOfVolumeId(doc, volume);
        if (room is null || room.LevelId == ElementId.InvalidElementId) return null;
        return doc.GetElement(room.LevelId) as Level;
    }

    /// <summary>Помещение объёма-источника: по RoomId из комментария, затем по ApplicationDataId (UniqueId).</summary>
    private static Room? RoomOfVolumeId(Document doc, Element volume)
    {
        var roomId = RoomIdFromComment(volume);
        if (ElementIdCompat.TryCreate(roomId, out var elementId) && elementId is not null)
        {
            if (doc.GetElement(elementId) is Room roomByComment) return roomByComment;
        }

        if (volume is not DirectShape shape || string.IsNullOrWhiteSpace(shape.ApplicationDataId)) return null;
        try
        {
            return doc.GetElement(shape.ApplicationDataId) as Room;
        }
        catch (Exception)
        {
            // UniqueId чужого документа — помещения в этом документе нет.
            return null;
        }
    }

    /// <summary>
    ///     Этажи внутренней отсечки: объёмы группируются по низу в 10-мм корзину (как
    ///     <c>inspect_source_floors</c> в источнике) и фильтруются по уровню помещения (Room.LevelId
    ///     объёма-источника из RoomId комментария). Объёмы помещений с исключаемым назначением (террасы,
    ///     эксплуатируемая кровля) не участвуют ни в контексте, ни в цели. Пустой
    ///     <paramref name="levelIds" /> — все этажи.
    /// </summary>
    internal static List<InternalFloor> InternalFloors(Document doc, bool aboveGroundOnly, IReadOnlyList<long> levelIds,
        string excludeRoomNames, List<string> messages)
    {
        var wanted = new HashSet<long>(levelIds ?? Array.Empty<long>());
        var excludedFragments = SplitExcludedRoomNames(excludeRoomNames);
        var sources = RoomVolumeSources(doc, aboveGroundOnly);
        var filteredByLevel = 0;
        var withoutRoom = 0;
        var excludedRooms = 0;
        var floors = new Dictionary<long, InternalFloor>();
        foreach (var source in sources)
        {
            var box = source.get_BoundingBox(null);
            if (box is null) continue;

            if (IsExcludedRoom(doc, source, excludedFragments))
            {
                excludedRooms++;
                continue;
            }

            var bottomMm = box.Min.Z * 304.8;
            var level = RoomLevel(doc, source);
            var levelId = level is null ? 0 : ElementIdCompat.ToLong(level.Id);
            if (wanted.Count > 0 && (!wanted.Contains(levelId) || level is null))
            {
                filteredByLevel++;
                continue;
            }

            if (level is null) withoutRoom++;

            // Группировка как в источнике: корзина 10 мм по отметке низа объёма.
            var bucket = (long)Math.Round(bottomMm / 10.0);
            if (!floors.TryGetValue(bucket, out var floor))
            {
                floor = new InternalFloor { BottomZMm = bucket * 10.0 };
                floors[bucket] = floor;
            }

            floor.Sources.Add(source);
            floor.SourceIds.Add(ElementIdCompat.ToLong(source.Id));
            if (levelId != 0 && !floor.LevelIds.Contains(levelId)) floor.LevelIds.Add(levelId);
            if (string.IsNullOrEmpty(floor.LevelName)) floor.LevelName = level?.Name ?? string.Empty;
        }

        if (sources.Count == 0)
        {
            messages.Add("3D-объёмы помещений не найдены: сначала выполните шаг «Создать 3D-объёмы» на вкладке «Главное».");
        }

        if (excludedRooms > 0)
        {
            messages.Add($"Исключены объёмы помещений террас/эксплуатируемой кровли (настройка «Исключаемые помещения»): {excludedRooms}.");
        }

        if (filteredByLevel > 0) messages.Add($"По фильтру уровней пропущено объёмов: {filteredByLevel}.");
        if (withoutRoom > 0) messages.Add($"Не удалось определить помещение объёма: {withoutRoom} (уровень не проверен).");
        return floors.Values.OrderBy(floor => floor.BottomZMm).ToList();
    }

    /// <summary>Части имён/назначений исключаемых помещений из строки настроек (через «;»/«,»).</summary>
    private static List<string> SplitExcludedRoomNames(string excludeRoomNames)
    {
        var fragments = new List<string>();
        if (string.IsNullOrWhiteSpace(excludeRoomNames)) return fragments;
        foreach (var fragment in excludeRoomNames.Split(CutoffDefaults.ExcludedRoomNameSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = fragment.Trim();
            if (trimmed.Length > 0) fragments.Add(trimmed);
        }

        return fragments;
    }

    /// <summary>Имена параметров помещения, по которым проверяется исключение (как в скриптах источника).</summary>
    private static readonly string[] ExcludedRoomPurposeParameters = { "Назначение", "Demo_Назначение" };

    /// <summary>
    ///     Помещение объёма исключено из внутренней отсечки: в его имени или назначении есть одна из
    ///     частей списка («эксплуатируемая кровля», «террас»). Над такими помещениями нет вышележащего
    ///     перекрытия, отсечка по ним не строится.
    /// </summary>
    private static bool IsExcludedRoom(Document doc, Element volume, IReadOnlyList<string> fragments)
    {
        if (fragments.Count == 0) return false;
        var room = RoomOfVolumeId(doc, volume);
        return room is not null && IsExcludedRoom(room, fragments);
    }

    /// <summary>Исключаемое помещение по его имени или параметрам назначения (терраса, кровля).</summary>
    private static bool IsExcludedRoom(Room room, IReadOnlyList<string> fragments)
    {
        if (fragments.Count == 0) return false;
        if (ContainsAnyFragment(room.Name, fragments)) return true;
        foreach (var parameterName in ExcludedRoomPurposeParameters)
        {
            if (ContainsAnyFragment(ParameterText(room, parameterName), fragments)) return true;
        }

        return false;
    }

    private static bool ContainsAnyFragment(string? text, IReadOnlyList<string> fragments)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var fragment in fragments)
        {
            if (text!.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }

        return false;
    }

    /// <summary>
    ///     Этажи внешней отсечки: витражи документа-источника (текущего или связи) группируются по
    ///     уровню, на котором стоят: берётся ближайший уровень не выше низа витража (допуск 500 мм),
    ///     поэтому панели одного этажа с разной подоконной отметкой попадают в один этаж. Если уровней
    ///     нет, этажи группируются по низу с точностью 10 мм. Пустой <paramref name="levelIds" /> — все этажи.
    /// </summary>
    /// <param name="doc">Документ, в который строятся отсечки.</param>
    /// <param name="linkNameContains">Часть имени связи с фасадной моделью; пусто — единственная подходящая.</param>
    /// <param name="facadeCode">Код(ы) классификатора фасада через «;», проверка по вхождению.</param>
    /// <param name="levelIds">Фильтр уровней; пусто — все.</param>
    /// <param name="messages">Сообщения операции: источник, число витражей, пропуски.</param>
    /// <param name="excludedFacadeComments">Комментарии фасада, исключаемые из отсечек.</param>
    /// <param name="outsideOffsetMm">Зазор от внешней грани витража до грани профиля, мм.</param>
    /// <param name="insideOffsetMm">Отступ контура внутрь витража, мм (низ поднимается, верх опускается).</param>
    internal static List<ExternalFloor> ExternalFloors(Document doc, string linkNameContains, string facadeCode,
        IReadOnlyList<long> levelIds, List<string> messages, IReadOnlyList<string>? excludedFacadeComments,
        double outsideOffsetMm, double insideOffsetMm)
    {
        var excludedComments = excludedFacadeComments ?? Array.Empty<string>();
        var codes = SplitFacadeCodes(facadeCode);
        var source = ResolveFacadeSource(doc, linkNameContains, codes, messages);
        var collection = CollectFacadeContours(doc, source.Document, source.Transform, source.LinkName, codes,
            excludedComments, Math.Max(0.0, outsideOffsetMm) / 304.8, Math.Max(0.0, insideOffsetMm) / 304.8);
        if (collection.Sources.Count == 0)
        {
            var details = new List<string>();
            if (collection.ExcludedByComment > 0)
                details.Add("исключено по комментарию фасада: " + collection.ExcludedByComment);
            if (collection.WithoutGeometry > 0)
                details.Add("без габарита: " + collection.WithoutGeometry);
            throw new InvalidOperationException(
                "В " + (source.LinkName.Length > 0 ? "связи «" + source.LinkName + "»" : "текущем документе")
                + " не найдены витражи: нет элементов, у типа которых «Код по классификатору» содержит «"
                + string.Join("; ", codes) + "»"
                + (details.Count > 0 ? " (" + string.Join("; ", details) + ")" : string.Empty)
                + ". Проверьте код фасада в настройках и загруженность связи.");
        }

        messages.Add("Витражей-источников: " + collection.Sources.Count
                     + " (по внешней грани: " + collection.FaceMode + ", по оси: " + collection.AxisMode + ").");
        if (collection.WithoutContour > 0)
            messages.Add("Витражей без пригодного контура пропущено: " + collection.WithoutContour + ".");
        if (collection.WithoutGeometry > 0)
            messages.Add("Витражей без габарита пропущено: " + collection.WithoutGeometry + ".");
        if (collection.ExcludedByComment > 0)
            messages.Add("Витражей с исключаемым комментарием фасада пропущено: " + collection.ExcludedByComment + ".");
        if (collection.ExcludedParts > 0)
            messages.Add("Частей витражей и проёмов с кодом фасада исключено: " + collection.ExcludedParts
                         + " (панели в составе стен-витражей, импосты, двери/окна — их контур уже описан витражом).");
        if (collection.OutwardUnknown > 0)
            messages.Add("Внешняя сторона здания не определена у " + collection.OutwardUnknown
                         + " витражей — контур смещён по нормали грани, проверьте положение отсечки.");

        var wanted = new HashSet<long>(levelIds ?? Array.Empty<long>());
        var levels = DocumentLevels(doc);
        var floors = new Dictionary<string, ExternalFloor>(StringComparer.Ordinal);
        var filteredByLevel = 0;
        foreach (var item in collection.Sources)
        {
            var bottomMm = Math.Round(item.MinZ * 304.8, 1);
            var level = FloorLevelOf(levels, item.MinZ);
            var levelId = level is null ? 0 : ElementIdCompat.ToLong(level.Id);
            if (wanted.Count > 0 && (level is null || !wanted.Contains(levelId)))
            {
                filteredByLevel++;
                continue;
            }

            // Витраж относится к уровню, на котором стоит: уровень не выше его низа. Это объединяет
            // панели одного этажа с разной подоконной отметкой в один этаж и не дробит их по 0,1 мм.
            var key = level is null ? "Z" + (long)Math.Round(bottomMm / 10.0) : "L" + levelId;
            if (!floors.TryGetValue(key, out var floor))
            {
                floor = new ExternalFloor
                {
                    BottomZMm = level is null ? bottomMm : Math.Round(level.Elevation * 304.8, 1),
                    LevelId = levelId,
                    LevelName = level?.Name ?? string.Empty
                };
                floors[key] = floor;
            }

            floor.Sources.Add(item);
            if (!floor.SourceIds.Contains(item.Id)) floor.SourceIds.Add(item.Id);
        }

        if (filteredByLevel > 0) messages.Add("По фильтру уровней пропущено витражей: " + filteredByLevel + ".");
        var result = floors.Values.OrderBy(floor => floor.BottomZMm).ToList();
        if (result.Count == 0)
            messages.Add("Этажи витражей не найдены: проверьте код фасада и фильтр уровней.");
        return result;
    }

    /// <summary>
    ///     Уровень, к которому относится витраж: ближайший уровень не выше его низа (допуск 500 мм).
    ///     Витраж ниже всех уровней относится к нижнему уровню. <see langword="null" /> — уровней в документе нет.
    /// </summary>
    private static Level? FloorLevelOf(IReadOnlyList<Level> levels, double minZ)
    {
        if (levels.Count == 0) return null;
        Level? best = null;
        foreach (var level in levels)
        {
            if (level.Elevation > minZ + 500.0 / 304.8) continue;
            if (best is null || level.Elevation > best.Elevation) best = level;
        }

        return best ?? levels.OrderBy(level => level.Elevation).First();
    }

    /// <summary>
    ///     Документ-источник витражей: подходящая загруженная связь, иначе текущий документ. Подходящая
    ///     связь — та, в которой есть элементы с кодом фасада у типа. Если подходящих связей несколько,
    ///     нужна часть имени; выгруженные связи и связи без витражей пропускаются с сообщением.
    /// </summary>
    private static (Document Document, Transform Transform, string LinkName) ResolveFacadeSource(Document doc,
        string linkNameContains, HashSet<string> codes, List<string> messages)
    {
        var needle = linkNameContains?.Trim() ?? string.Empty;
        var links = new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>()
            .Where(link => needle.Length == 0 || link.Name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();
        var suitable = new List<(RevitLinkInstance Link, Document Document)>();
        var unloaded = new List<string>();
        foreach (var link in links)
        {
            var linked = link.GetLinkDocument();
            if (linked is null)
            {
                unloaded.Add(link.Name);
                continue;
            }

            if (HasFacadeElements(linked, codes)) suitable.Add((link, linked));
        }

        if (suitable.Count > 1)
        {
            throw new InvalidOperationException(
                "Витражные элементы найдены в нескольких связях: "
                + string.Join(", ", suitable.Select(item => "«" + item.Link.Name + "»"))
                + ". Укажите часть имени связи с фасадной моделью.");
        }

        if (suitable.Count == 1)
        {
            var chosen = suitable[0];
            messages.Add("Источник витражей — связь «" + chosen.Link.Name + "».");
            return (chosen.Document, chosen.Link.GetTotalTransform(), chosen.Link.Name);
        }

        if (links.Count == 0)
            messages.Add("Связей нет — внешняя отсечка строится по витражам текущего документа.");
        else if (unloaded.Count > 0)
            messages.Add("Связи с фасадной моделью не загружены (" + string.Join(", ", unloaded)
                         + ") — внешняя отсечка строится по витражам текущего документа.");
        else
            messages.Add("В связях не найдены витражи с кодом фасада — внешняя отсечка строится по витражам текущего документа.");
        return (doc, Transform.Identity, string.Empty);
    }

    /// <summary>
    ///     Создаёт внутреннюю отсечку этажа одной транзакцией: удаляет прежние экземпляры (все — на
    ///     первом этаже прогона, на остальных — только по своим источникам), ставит экземпляры,
    ///     разворачивает сечение внутрь помещения и проверяет ориентацию.
    /// </summary>
    /// <param name="doc">Документ модели.</param>
    /// <param name="options">Параметры операции.</param>
    /// <param name="symbol">Типоразмер семейства внутренней отсечки.</param>
    /// <param name="worksets">Сервис рабочих наборов.</param>
    /// <param name="worksetId">Рабочий набор отсечек; <see cref="WorksetId.InvalidWorksetId" /> — не назначать.</param>
    /// <param name="segments">Оси отсечки этажа (уже отфильтрованы по целевому этажу).</param>
    /// <param name="deleteSourceIds">Источники, отсечки которых удаляются перед созданием.</param>
    /// <param name="deleteAll">Удалить все внутренние отсечки плагина (первый этаж прогона).</param>
    /// <param name="context">Кэш контекста документа.</param>
    /// <param name="messages">Сообщения операции (рабочий набор, ориентация).</param>
    internal static CutoffFloorBuildRow BuildInternalFloor(Document doc, InternalCutoffOptions options, FamilySymbol symbol,
        WorksetService worksets, WorksetId worksetId, IReadOnlyList<Segment> segments, double bottomZMm,
        IReadOnlyList<long> deleteSourceIds, bool deleteAll, CutoffContext context, List<string> messages)
    {
        var row = new CutoffFloorBuildRow { Planned = segments.Count, BottomZMm = bottomZMm };
        var failures = new List<string>();
        var nativeLengths = new List<double>();
        var placed = new List<(FamilyInstance Instance, Segment Segment)>();
        var worksetFailures = 0;
        var justificationWritable = true;
        var warnings = new CutoffWarningPreprocessor();

        using (var transaction = new Transaction(doc, "Отсечки: внутренняя отсечка этажа"))
        {
            transaction.Start();
            ConfigureCutoffTransaction(transaction, warnings);

            row.DeletedPrevious = deleteAll
                ? DeleteInternalExisting(doc)
                : DeleteInternalForSources(doc, deleteSourceIds);
            if (!symbol.IsActive)
            {
                symbol.Activate();
                doc.Regenerate();
            }

            foreach (var segment in segments)
            {
                var instance = CreateNativeInstance(doc, symbol, segment, context.Levels);
                if (worksetId != WorksetId.InvalidWorksetId && !worksets.TryAssign(instance, worksetId)) worksetFailures++;
                SetInstanceComment(instance, CutoffDefaults.InternalCutoffCommentPrefix
                                             + "|source=" + SourceMarker(segment)
                                             + "|geometry_source=" + segment.SourceId
                                             + "|kind=" + segment.Kind);
                placed.Add((instance, segment));
            }

            doc.Regenerate();
            justificationWritable = OrientInstances(doc, placed);
            foreach (var item in ValidationItems(placed, options.ValidationLimit))
            {
                var extents = InwardExtents(item.Instance, item.Segment);
                var threshold = CutoffDefaults.InternalLegMm * 0.65 / 304.8;
                if (extents.Item1 >= threshold && extents.Item2 >= threshold) continue;
                var rotation = item.Instance.get_Parameter(BuiltInParameter.STRUCTURAL_BEND_DIR_ANGLE)?.AsDouble() ?? 0;
                failures.Add(item.Instance.Id + ":" + item.Segment.Kind
                                               + ":A=" + Math.Round(extents.Item1 * 304.8, 1)
                                               + ":B=" + Math.Round(extents.Item2 * 304.8, 1)
                                               + ":inside=" + item.Segment.InteriorScores
                                               + ":rot=" + Math.Round(rotation * 180.0 / Math.PI, 1));
            }

            if (failures.Count > 0 && options.StrictValidation)
            {
                throw new InvalidOperationException("Сечение внутренней отсечки не попало внутрь помещения: "
                                                    + string.Join(", ", failures.Take(5)));
            }

            RestorePlacementLines(placed);
            doc.Regenerate();
            foreach (var item in placed) nativeLengths.Add(NativeLength(item.Instance));

            var status = transaction.Commit();
            if (status != TransactionStatus.Committed)
                throw new InvalidOperationException(
                    $"Транзакция внутренней отсечки не зафиксирована: {status}." + DescribeWarnings(warnings));
        }

        row.Created = placed.Count;
        row.CreatedIds = placed.Select(item => ElementIdCompat.ToLong(item.Instance.Id)).ToList();
        row.NativeLengthMm = Math.Round(nativeLengths.Sum() * 304.8, 1);
        row.OrientationFailures = failures.Count;
        row.Status = CutoffFloorStatus.Created;
        if (worksetFailures > 0)
        {
            messages.Add($"Не удалось назначить рабочий набор {worksetFailures} экземплярам этажа "
                         + FormatMillimetres(row.BottomZMm) + " — проверьте права на набор.");
        }

        if (!justificationWritable)
        {
            messages.Add("Параметры «Выравнивание по оси Y/Z» семейства не найдены или только для чтения: "
                         + "сечение выставлено только поворотом — проверьте профиль на выборке.");
        }

        if (failures.Count > 0)
        {
            row.Messages = new[] { $"Не прошли проверку ориентации: {failures.Count}. " + failures[0] };
        }

        return row;
    }

    /// <summary>
    ///     Создаёт внешнюю отсечку этажа одной транзакцией: удаляет прежние экземпляры, ставит
    ///     центрированный профиль по осям контура витражей, отключает примыкания. Предупреждения Revit
    ///     подавляются; ошибка на одном отрезке (например, вертикальный торец, который семейство не
    ///     принимает) не отменяет весь этаж — она попадает в примечания.
    /// </summary>
    internal static CutoffFloorBuildRow BuildExternalFloor(Document doc, FamilySymbol symbol, WorksetService worksets,
        WorksetId worksetId, IReadOnlyList<Segment> segments, double bottomZMm, IReadOnlyList<long> deleteSourceIds,
        bool deleteAll, IReadOnlyList<Level> levels, List<string> messages)
    {
        var row = new CutoffFloorBuildRow { Planned = segments.Count, BottomZMm = bottomZMm };
        var nativeLengths = new List<double>();
        var placed = new List<(FamilyInstance Instance, Segment Segment)>();
        var worksetFailures = 0;
        var createFailures = 0;
        var firstFailure = string.Empty;
        var warnings = new CutoffWarningPreprocessor();

        using (var transaction = new Transaction(doc, "Отсечки: внешняя отсечка этажа"))
        {
            transaction.Start();
            ConfigureCutoffTransaction(transaction, warnings);

            row.DeletedPrevious = deleteAll
                ? DeleteExternalExisting(doc)
                : DeleteExternalForSources(doc, deleteSourceIds);
            if (!symbol.IsActive)
            {
                symbol.Activate();
                doc.Regenerate();
            }

            foreach (var segment in segments)
            {
                FamilyInstance instance;
                try
                {
                    instance = CreateNativeInstance(doc, symbol, segment, levels);
                }
                catch (Exception exception)
                {
                    createFailures++;
                    if (firstFailure.Length == 0) firstFailure = segment.Kind + ": " + exception.Message;
                    continue;
                }

                if (worksetId != WorksetId.InvalidWorksetId && !worksets.TryAssign(instance, worksetId)) worksetFailures++;
                SetInstanceComment(instance, ExternalCutoffComment(segment));
                placed.Add((instance, segment));
            }

            doc.Regenerate();
            foreach (var item in placed)
            {
                var instance = item.Instance;
                try
                {
                    try
                    {
                        StructuralFramingUtils.DisallowJoinAtEnd(instance, 0);
                        StructuralFramingUtils.DisallowJoinAtEnd(instance, 1);
                    }
                    catch (Exception)
                    {
                        // Семейство без несущей линии не поддерживает примыкания — параметры ниже всё равно пишем.
                    }

                    // «Примыкание в начале/в конце» — параметры типа семейства (имена локаль-зависимы):
                    // нули отключают подрезку торцов на концах балки.
                    TrySetLookupDouble(instance, "Примыкание в начале", 0.0);
                    TrySetLookupDouble(instance, "Примыкание в конце", 0.0);

                    var intended = item.Segment.Line.Clone();
                    if (instance.Location is LocationCurve location && location.Curve is not null)
                    {
                        var current = location.Curve;
                        if (current.GetEndPoint(0).DistanceTo(intended.GetEndPoint(1))
                            < current.GetEndPoint(0).DistanceTo(intended.GetEndPoint(0)))
                        {
                            intended = intended.CreateReversed();
                        }

                        location.Curve = intended;
                    }

                    nativeLengths.Add(NativeLength(instance));
                }
                catch (Exception exception)
                {
                    createFailures++;
                    if (firstFailure.Length == 0) firstFailure = item.Segment.Kind + ": " + exception.Message;
                }
            }

            var status = transaction.Commit();
            if (status != TransactionStatus.Committed)
                throw new InvalidOperationException(
                    $"Транзакция внешней отсечки не зафиксирована: {status}." + DescribeWarnings(warnings));
        }

        row.Created = placed.Count;
        row.CreatedIds = placed.Select(item => ElementIdCompat.ToLong(item.Instance.Id)).ToList();
        row.NativeLengthMm = Math.Round(nativeLengths.Sum() * 304.8, 1);
        row.Status = CutoffFloorStatus.Created;
        if (worksetFailures > 0)
        {
            messages.Add($"Не удалось назначить рабочий набор {worksetFailures} экземплярам этажа "
                         + FormatMillimetres(row.BottomZMm) + " — проверьте права на набор.");
        }

        if (createFailures > 0)
        {
            var failure = $"Не удалось поставить {createFailures} экземпляров этажа "
                          + FormatMillimetres(row.BottomZMm) + " — " + firstFailure;
            messages.Add(failure);
            row.Messages = new[] { failure };
        }

        return row;
    }

    /// <summary>
    ///     Настраивает транзакцию этапа отсечек: предупреждения удаляются препроцессором и не доходят
    ///     до диалогов, мини-предупреждения откладываются до конца транзакции.
    /// </summary>
    /// <param name="transaction">Транзакция этапа.</param>
    /// <param name="preprocessor">Препроцессор, который удаляет предупреждения и запоминает их тексты.</param>
    private static void ConfigureCutoffTransaction(Transaction transaction, CutoffWarningPreprocessor preprocessor)
    {
        var failureOptions = transaction.GetFailureHandlingOptions();
        // При подавленных диалогах операции предупреждение откатывает транзакцию (Commit() →
        // RolledBack без исключения), поэтому оно должно быть удалено до обработки Revit: иначе
        // этаж остаётся без отсечки, хотя оси найдены. Диалоги подавляются вокруг всего цикла по
        // этажам в InternalCutoffService/ExternalCutoffService.
        failureOptions.SetFailuresPreprocessor(preprocessor);
        failureOptions.SetDelayedMiniWarnings(true);
        transaction.SetFailureHandlingOptions(failureOptions);
    }

    /// <summary>
    ///     Дополнение к сообщению об откате транзакции: какие предупреждения Revit были удалены
    ///     (пусто — предупреждений не было). Откат означает, что кроме предупреждений Revit увидел
    ///     неразрешаемую ошибку; её текст Revit в статус транзакции не отдаёт.
    /// </summary>
    private static string DescribeWarnings(CutoffWarningPreprocessor preprocessor)
    {
        var warnings = preprocessor.Describe();
        return warnings.Length == 0 ? string.Empty : " Предупреждения Revit: " + warnings;
    }

    /// <summary>Разворачивает сечение экземпляров внутрь помещения перебором четырёх углов поворота.</summary>
    /// <returns><see langword="false" /> — параметры выравнивания сечения не записываются.</returns>
    private static bool OrientInstances(Document doc, List<(FamilyInstance Instance, Segment Segment)> placed)
    {
        var angles = new[] { 0.0, Math.PI / 2.0, Math.PI, Math.PI * 3.0 / 2.0 };
        var bestScores = new double[placed.Count];
        var bestAngles = new double[placed.Count];
        for (var i = 0; i < bestScores.Length; i++) bestScores[i] = double.MinValue;
        var justificationWritable = true;

        foreach (var angle in angles)
        {
            for (var i = 0; i < placed.Count; i++)
            {
                var item = placed[i];
                if (item.Instance.Location is LocationCurve location) location.Curve = item.Segment.Line.Clone();
                item.Instance.get_Parameter(BuiltInParameter.STRUCTURAL_BEND_DIR_ANGLE).Set(angle);
                if (!TrySetLookupDouble(item.Instance, "Выравнивание по оси Y", 0.0)) justificationWritable = false;
                if (!TrySetLookupDouble(item.Instance, "Выравнивание по оси Z", 0.0)) justificationWritable = false;
            }

            doc.Regenerate();
            for (var i = 0; i < placed.Count; i++)
            {
                var extents = InwardExtents(placed[i].Instance, placed[i].Segment);
                var score = Math.Min(extents.Item1, extents.Item2);
                if (score <= bestScores[i]) continue;
                bestScores[i] = score;
                bestAngles[i] = angle;
            }
        }

        for (var i = 0; i < placed.Count; i++)
        {
            var item = placed[i];
            if (item.Instance.Location is LocationCurve location) location.Curve = item.Segment.Line.Clone();
            item.Segment.PlacementLine = item.Segment.Line.Clone();
            item.Instance.get_Parameter(BuiltInParameter.STRUCTURAL_BEND_DIR_ANGLE).Set(bestAngles[i]);
            TrySetLookupDouble(item.Instance, "Выравнивание по оси Y", 0.0);
            TrySetLookupDouble(item.Instance, "Выравнивание по оси Z", 0.0);
        }

        doc.Regenerate();
        return justificationWritable;
    }

    /// <summary>
    ///     Возвращает оси этажа в исходное положение после перебора поворотов и отключает примыкания,
    ///     чтобы Revit не «притянул» балку к соседним элементам и ось не уехала.
    /// </summary>
    private static void RestorePlacementLines(List<(FamilyInstance Instance, Segment Segment)> placed)
    {
        foreach (var item in placed)
        {
            var intended = (item.Segment.PlacementLine ?? item.Segment.Line).Clone();
            try
            {
                StructuralFramingUtils.DisallowJoinAtEnd(item.Instance, 0);
                StructuralFramingUtils.DisallowJoinAtEnd(item.Instance, 1);
            }
            catch (Exception)
            {
                // Примыкания отключить не удалось — ось всё равно возвращается на место.
            }

            if (item.Instance.Location is not LocationCurve location) continue;
            var current = location.Curve;
            if (current.GetEndPoint(0).DistanceTo(intended.GetEndPoint(1))
                < current.GetEndPoint(0).DistanceTo(intended.GetEndPoint(0)))
            {
                intended = intended.CreateReversed();
            }

            location.Curve = intended;
        }
    }

    /// <summary>Выборка экземпляров для проверки ориентации: 0 — не проверять, &lt; 0 — все, &gt; 0 — страйдовая выборка.</summary>
    private static IEnumerable<(FamilyInstance Instance, Segment Segment)> ValidationItems(
        List<(FamilyInstance Instance, Segment Segment)> placed, int limit)
    {
        if (limit == 0) yield break;
        if (limit < 0 || placed.Count <= limit)
        {
            foreach (var item in placed) yield return item;
            yield break;
        }

        var stride = Math.Max(1, placed.Count / limit);
        var taken = 0;
        for (var i = 0; i < placed.Count && taken < limit; i += stride)
        {
            yield return placed[i];
            taken++;
        }
    }

    private static double NativeLength(FamilyInstance instance)
    {
        var parameter = instance.get_Parameter(BuiltInParameter.INSTANCE_LENGTH_PARAM);
        if (parameter is not null) return parameter.AsDouble();
        return (instance.Location as LocationCurve)?.Curve.Length ?? 0;
    }

    /// <summary>
    ///     Пишет комментарий экземпляра. У параметра «Комментарии» ограниченная длина, а маркеры
    ///     источников у склеенной линии могут быть длинными: хвост обрезается, чтобы запись не
    ///     сорвала транзакцию этажа.
    /// </summary>
    private static void SetInstanceComment(Element element, string comment)
    {
        var parameter = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
        if (parameter is null || parameter.IsReadOnly) return;
        const int maxLength = 1000;
        parameter.Set(comment.Length <= maxLength ? comment : comment.Substring(0, maxLength));
    }

    /// <summary>
    ///     Маркер источников для комментария отсечки: основной источник плюс все источники, из
    ///     которых линия была склеена (<c>source=1;2;3</c>). По нему фильтр этажей понимает, к каким
    ///     этажам относится элемент.
    /// </summary>
    private static string SourceMarker(Segment segment)
    {
        var sources = new List<long> { segment.EnvelopeSourceId };
        sources.AddRange(segment.MergedSourceIds);
        return string.Join(";", sources.Distinct());
    }

    /// <summary>
    ///     Маркер витражей-источников в комментарии внешней отсечки: по каким витражам построен
    ///     элемент (<c>curtain=Id123;«Связь»:Id45</c>). У склеенной линии перечисляются все витражи;
    ///     очень длинный список сокращается, чтобы не упереться в лимит параметра «Комментарии».
    /// </summary>
    private static string CurtainMarker(Segment segment)
    {
        var labels = segment.CurtainLabels.Distinct(StringComparer.Ordinal).ToList();
        if (labels.Count == 0) return string.Empty;
        const int maxLabels = 12;
        var text = string.Join(";", labels.Take(maxLabels));
        if (labels.Count > maxLabels) text += ";+" + (labels.Count - maxLabels);
        return "|" + CutoffDefaults.CurtainCommentToken + text;
    }

    /// <summary>
    ///     Комментарий внешней отсечки: сначала маркеры, которые должны пережить обрезку параметра
    ///     («curtain=» и «kind=»), затем «source=» — список источников сокращается, если не влезает
    ///     в лимит «Комментариев». Так информация о витраже-источнике не теряется даже на длинной
    ///     склеенной линии.
    /// </summary>
    private static string ExternalCutoffComment(Segment segment)
    {
        const int maxLength = 1000;
        var head = CutoffDefaults.ExternalCutoffCommentPrefix + CurtainMarker(segment) + "|kind=" + segment.Kind;
        var sources = new List<long> { segment.EnvelopeSourceId };
        sources.AddRange(segment.MergedSourceIds);
        sources = sources.Distinct().ToList();
        var kept = new List<long>();
        foreach (var source in sources)
        {
            var candidate = head + "|source=" + string.Join(";", kept.Append(source));
            if (candidate.Length > maxLength - 12) break;
            kept.Add(source);
        }

        var marker = kept.Count == 0 ? "0" : string.Join(";", kept);
        if (kept.Count < sources.Count) marker += ";+" + (sources.Count - kept.Count);
        return head + "|source=" + marker;
    }

    /// <summary>Пишет числовой параметр по имени, если он найден и записываемый.</summary>
    private static bool TrySetLookupDouble(Element element, string parameterName, double value)
    {
        var parameter = element.LookupParameter(parameterName);
        if (parameter is null || parameter.IsReadOnly) return false;
        parameter.Set(value);
        return true;
    }

    /// <summary>
    ///     Удаляет все внутренние отсечки плагина: экземпляры семейств с префиксом
    ///     <c>Demo_FireCutoff_</c>. Возвращает число удалённых объектов.
    /// </summary>
    internal static int DeleteInternalExisting(Document doc)
        => DeleteCutoffInstances(doc, InternalFamilyPrefix, null);

    /// <summary>
    ///     Удаляет все прежние внутренние отсечки плагина отдельной транзакцией. Нужно, когда полный
    ///     прогон не нашёл ни одного отрезка по наружным фасадам: отсечки, построенные ранее по
    ///     внутренним витражам, не должны оставаться в модели.
    /// </summary>
    internal static int RemoveAllInternalCutoffs(Document doc)
    {
        using var transaction = new Transaction(doc, "Отсечки: удалить прежние внутренние отсечки");
        transaction.Start();
        ConfigureCutoffTransaction(transaction, new CutoffWarningPreprocessor());
        var deleted = DeleteInternalExisting(doc);
        transaction.Commit();
        return deleted;
    }

    /// <summary>Удаляет внутренние отсечки только указанных источников (маркер source= в комментарии).</summary>
    private static int DeleteInternalForSources(Document doc, IReadOnlyList<long> sourceIds)
        => DeleteCutoffInstances(doc, InternalFamilyPrefix, sourceIds);

    /// <summary>Удаляет все внешние отсечки плагина (по префиксу семейства); возвращает число удалённых.</summary>
    private static int DeleteExternalExisting(Document doc) => DeleteCutoffInstances(doc, ExternalFamilyPrefix, null);

    /// <summary>Удаляет внешние отсечки только указанных источников (маркер source= в комментарии).</summary>
    private static int DeleteExternalForSources(Document doc, IReadOnlyList<long> sourceIds)
        => DeleteCutoffInstances(doc, ExternalFamilyPrefix, sourceIds);

    /// <summary>
    ///     Удаляет все прежние внешние отсечки плагина отдельной транзакцией. Нужно, когда полный
    ///     прогон не нашёл ни одного витража с контуром: прежние отсечки не должны оставаться в модели.
    /// </summary>
    internal static int RemoveAllExternalCutoffs(Document doc)
    {
        using var transaction = new Transaction(doc, "Отсечки: удалить прежние внешние отсечки");
        transaction.Start();
        ConfigureCutoffTransaction(transaction, new CutoffWarningPreprocessor());
        var deleted = DeleteExternalExisting(doc);
        transaction.Commit();
        return deleted;
    }

    /// <summary>Удаляет внешние отсечки указанных витражей (маркер source= в комментарии) отдельной транзакцией.</summary>
    internal static int RemoveExternalForSources(Document doc, IReadOnlyList<long> sourceIds)
    {
        if (sourceIds.Count == 0) return 0;
        using var transaction = new Transaction(doc, "Отсечки: удалить прежние внешние отсечки этажа");
        transaction.Start();
        ConfigureCutoffTransaction(transaction, new CutoffWarningPreprocessor());
        var deleted = DeleteExternalForSources(doc, sourceIds);
        transaction.Commit();
        return deleted;
    }

    /// <summary>
    ///     Удаляет экземпляры отсечек по префиксу семейства; при заданных источниках — только те, у
    ///     которых в комментарии есть маркер <c>source=&lt;id&gt;|</c> одного из них.
    /// </summary>
    private static int DeleteCutoffInstances(Document doc, string familyPrefix, IReadOnlyList<long>? sourceIds)
    {
        var allowed = sourceIds is null ? null : new HashSet<long>(sourceIds);
        var ids = new List<ElementId>();
        foreach (var instance in new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
        {
            var family = instance.Symbol?.Family;
            if (family is null || !family.Name.StartsWith(familyPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (allowed is not null && !SourceIdsFromComment(instance).Any(allowed.Contains)) continue;
            ids.Add(instance.Id);
        }

        if (ids.Count == 0) return 0;
        doc.Delete(ids);
        return ids.Count;
    }

    /// <summary>
    ///     Число отсечек плагина, чьи источники НЕ входят в <paramref name="allowedSources" />: при
    ///     фильтре уровней они не удалялись и остались в модели (защита от удаления чужих этажей).
    /// </summary>
    internal static int CountCutoffsOutsideSources(Document doc, string familyPrefix, IReadOnlyCollection<long> allowedSources)
    {
        var allowed = new HashSet<long>(allowedSources);
        var count = 0;
        foreach (var instance in new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
        {
            var family = instance.Symbol?.Family;
            if (family is null || !family.Name.StartsWith(familyPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (SourceIdsFromComment(instance).Any(allowed.Contains)) continue;
            count++;
        }

        return count;
    }

    /// <summary>Приводит найденные оси к строкам отчёта (без записи в модель).</summary>
    internal static List<CutoffSegmentRow> SegmentRows(IEnumerable<Segment> segments, double floorBottomZMm)
    {
        var rows = new List<CutoffSegmentRow>();
        foreach (var segment in segments)
        {
            var start = segment.Line.GetEndPoint(0);
            var end = segment.Line.GetEndPoint(1);
            rows.Add(new CutoffSegmentRow
            {
                FloorBottomZMm = floorBottomZMm,
                SourceId = segment.EnvelopeSourceId,
                WallId = segment.WallId,
                Kind = segment.Kind,
                CurveType = segment.Line.GetType().Name,
                WallDistanceMm = Math.Round(segment.WallDistance * 304.8, 1),
                LengthMm = Math.Round(segment.Line.Length * 304.8, 1),
                StartXMm = Math.Round(start.X * 304.8, 1),
                StartYMm = Math.Round(start.Y * 304.8, 1),
                StartZMm = Math.Round(start.Z * 304.8, 1),
                EndXMm = Math.Round(end.X * 304.8, 1),
                EndYMm = Math.Round(end.Y * 304.8, 1),
                EndZMm = Math.Round(end.Z * 304.8, 1)
            });
        }

        return rows;
    }

    /// <summary>Число отрезков по видам (kind) для отчёта.</summary>
    internal static Dictionary<string, int> KindCounts(IEnumerable<Segment> segments)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var segment in segments)
        {
            counts.TryGetValue(segment.Kind, out var count);
            counts[segment.Kind] = count + 1;
        }

        return counts;
    }

    /// <summary>Суммарная длина осей, мм.</summary>
    internal static double TotalLengthMm(IEnumerable<Segment> segments)
        => Math.Round(segments.Sum(segment => segment.Line.Length) * 304.8, 1);

    /// <summary>Причины отбраковки и их число, как в источнике (для отчёта).</summary>
    internal static Dictionary<string, int> ExcludedCounts(FindResult result)
        => new(result.Excluded, StringComparer.Ordinal);

    /// <summary>Подпись причин отбраковки для строки результата.</summary>
    internal static string ExcludedText(FindResult result)
        => string.Join("; ", result.Excluded.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key + ": " + pair.Value));

    /// <summary>Отметка в миллиметрах для сообщений интерфейса.</summary>
    public static string FormatMillimetres(double millimetres)
        => Math.Round(millimetres, 1).ToString("0.#", CultureInfo.CurrentCulture);

    /// <summary>Ищет оси внутренней отсечки по объёмам-источникам этажа (контекст — предыдущий + текущий этаж).</summary>
    internal static FindResult FindInternal(Document doc, IReadOnlyList<Element> sources, double wallTolerance,
        double supportTolerance, bool deduplicateInterstory, CutoffContext context)
        => Find(doc, sources, wallTolerance, supportTolerance, deduplicateInterstory, context);

    /// <summary>Ищет оси внешней отсечки этажа по контурам витражей.</summary>
    /// <param name="floor">Этаж: витражи с построенными контурами.</param>
    internal static FindResult FindExternal(ExternalFloor floor)
        => FindExternalContours(floor);
}
