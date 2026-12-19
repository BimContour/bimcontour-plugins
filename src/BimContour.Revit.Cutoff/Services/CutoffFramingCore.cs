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
///     Геометрическое ядро построения пожарных отсечек: поиск осей отсечки по граням 3D-объёмов
///     помещений (внутренняя) и по контуру витражей — элементов с кодом фасада у типа (внешняя).
///     Перенесено из прежней редакции (<c>FireCutoffFraming.cs</c>) с сохранением
///     алгоритма внутренней отсечки: допуски, ключи дедупликации и последовательность фильтров
///     оставлены как в источнике; внешняя отсечка переработана по контуру витражей.
/// </summary>
/// <remarks>
///     Все методы вызываются на Revit-потоке внутри одной операции; <see cref="CutoffContext" />
///     собирает стены/витражи/колонны/уровни документа один раз на прогон, чтобы цикл по этажам
///     не перечитывал документ. Размеры внутри — футы Revit, в отчётах и опциях — миллиметры.
/// </remarks>
internal static partial class CutoffFramingCore
{
    /// <summary>ApplicationId объёмов помещений, создаваемых этим плагином.</summary>
    public const string RoomVolumeApplicationId = CutoffDefaults.RoomVolumeApplicationId;

    /// <summary>Префикс имён семейств внутренней отсечки (контракт удаления и инспекции).</summary>
    public const string InternalFamilyPrefix = "Demo_FireCutoff_";

    /// <summary>Префикс имён семейств внешней отсечки (контракт удаления и инспекции).</summary>
    public const string ExternalFamilyPrefix = "Demo_ExternalFireCutoff_";

    /// <summary>
    ///     Имя параметра кода классификатора стены. Параметр проектный (не built-in), поэтому ищется
    ///     по локализованному имени, как в источнике; отсутствие параметра не ошибка — стена просто
    ///     не считается фасадной по коду.
    /// </summary>
    private const string ClassifierCodeParameterName = "Код по классификатору";
    /// <summary>
    ///     Препроцессор ошибок транзакции этапа отсечек: предупреждения Revit удаляются, а их тексты
    ///     запоминаются для сообщения об откате. Иначе предупреждение (например, «Балка или раскос
    ///     слегка отклонились от оси» у горизонтального отрезка отсечки) при подавленных диалогах
    ///     откатывает транзакцию: <c>Transaction.Commit()</c> возвращает
    ///     <c>TransactionStatus.RolledBack</c> без исключения, и этаж остаётся без отсечки.
    /// </summary>
    /// <remarks>
    ///     Регистрируется на транзакции через <c>FailureHandlingOptions.SetFailuresPreprocessor</c>
    ///     (внутренняя и внешняя отсечка, транзакции удаления прежних отсечек). Подавление диалогов
    ///     операции (<c>RevitContext.BeginDialogSuppressionScope</c>) не даёт пользователю подтвердить
    ///     предупреждение, и Revit трактует его как отмену; то же поведение описано в
    ///     <c>TepWarningSuppressor</c> модуля ТЭП.
    /// </remarks>
    internal sealed class CutoffWarningPreprocessor : IFailuresPreprocessor
    {
        /// <summary>Сколько текстов предупреждений запоминать — хватает для диагностики отката.</summary>
        private const int MaxCollectedWarnings = 5;

        private readonly List<string> _warnings = new();

        /// <inheritdoc />
        public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
        {
            foreach (var message in failuresAccessor.GetFailureMessages())
            {
                if (message.GetSeverity() != FailureSeverity.Warning) continue;
                if (_warnings.Count < MaxCollectedWarnings) _warnings.Add(message.GetDescriptionText());
                failuresAccessor.DeleteWarning(message);
            }

            return FailureProcessingResult.Continue;
        }

        /// <summary>Тексты удалённых предупреждений через « | »; пусто — предупреждений не было.</summary>
        public string Describe() => string.Join(" | ", _warnings);
    }

    /// <summary>Вертикальная грань объёма помещения, прижатая к фасадной (витражной) стене.</summary>
    internal sealed class FaceSpec
    {
        public long SourceId;
        public Element? SourceElement;
        public FacadeWallSpec Wall = null!;
        public XYZ Normal = null!;
        public XYZ Center = null!;
        public List<Curve> Boundary = new();
        public double MatchDistance;
    }

    /// <summary>Осевая линия фасадной стены в координатах проекта; у стены из связи <see cref="Id" /> отрицательный.</summary>
    internal sealed class FacadeWallSpec
    {
        public long Id;
        public Curve Curve = null!;
        public bool Linked;
        public double MinX;
        public double MaxX;
        public double MinY;
        public double MaxY;
    }

    private static FacadeWallSpec MakeFacadeWall(long id, Curve curve, bool linked)
    {
        var points = curve.Tessellate();
        return new FacadeWallSpec
        {
            Id = id,
            Curve = curve,
            Linked = linked,
            MinX = points.Min(x => x.X),
            MaxX = points.Max(x => x.X),
            MinY = points.Min(x => x.Y),
            MaxY = points.Max(x => x.Y)
        };
    }

    /// <summary>Ось будущего экземпляра отсечки и направления, задающие поворот профиля внутрь помещения.</summary>
    internal sealed class Segment
    {
        public long SourceId;
        public long EnvelopeSourceId;

        /// <summary>
        ///     Элемент-объём помещения для проверки квадранта. Ссылка на элемент сохраняется, потому что
        ///     на Revit 2022/2023 64-битный id приходит отрицательным long и заново не собирается.
        /// </summary>
        public Element? EnvelopeElement;
        public long WallId;
        public Curve Line = null!;
        public Curve? PlacementLine;
        public XYZ InwardA = null!;
        public XYZ InwardB = null!;
        public string Kind = string.Empty;
        public string InteriorScores = string.Empty;
        public double WallDistance;

        /// <summary>
        ///     Дополнительные источники (объёмы помещений/стены), из которых собрана эта линия: при
        ///     склейке соседних отрезков в один элемент комментарий перечисляет все источники, иначе
        ///     фильтр этажей не смог бы удалить/сохранить элемент по источнику.
        /// </summary>
        public readonly List<long> MergedSourceIds = new List<long>();

        /// <summary>
        ///     Подписи витражей-источников внешней отсечки: в комментарий элемента попадает, по каким
        ///     витражам он построен (при склейке соседних отрезков — все витражи линии).
        /// </summary>
        public readonly List<string> CurtainLabels = new List<string>();
    }

    /// <summary>Результат поиска осей: отрезки и счётчики причин отбраковки.</summary>
    internal sealed class FindResult
    {
        public readonly List<Segment> Segments = new List<Segment>();
        public readonly Dictionary<string, int> Excluded = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Число граней, найденных у каждого источника-объёма (для подсчёта граней цели без контекста).</summary>
        public readonly Dictionary<long, int> FacesBySource = new Dictionary<long, int>();

        public int FacadeFaces;

        public void Exclude(string reason)
        {
            if (!Excluded.ContainsKey(reason)) Excluded[reason] = 0;
            Excluded[reason]++;
        }
    }

    private static IEnumerable<Solid> Solids(GeometryElement geometry)
    {
        if (geometry == null) yield break;
        foreach (var item in geometry)
        {
            var solid = item as Solid;
            if (solid != null && solid.Volume > 1e-9) { yield return solid; continue; }
            var instance = item as GeometryInstance;
            if (instance == null) continue;
            foreach (var nested in Solids(instance.GetInstanceGeometry())) yield return nested;
        }
    }

    private static XYZ Midpoint(Face face)
    {
        var box = face.GetBoundingBox();
        return face.Evaluate(new UV((box.Min.U + box.Max.U) / 2.0, (box.Min.V + box.Max.V) / 2.0));
    }

    private static XYZ Normal(Face face)
    {
        var box = face.GetBoundingBox();
        return face.ComputeNormal(new UV((box.Min.U + box.Max.U) / 2.0, (box.Min.V + box.Max.V) / 2.0)).Normalize();
    }

    private static IntersectionResult? SafeProject(Curve? curve, XYZ point)
    {
        try { return curve?.Project(point); }
        catch { return null; }
    }

    private static Tuple<FacadeWallSpec, double>? NearestCurtainWall(IEnumerable<FacadeWallSpec> walls, XYZ point, XYZ normal, double tolerance)
    {
        FacadeWallSpec? best = null;
        var bestDistance = double.MaxValue;
        foreach (var wall in walls)
        {
            var curve = wall.Curve;
            if (curve == null) continue;
            var faceMatchTolerance = tolerance;
            if (point.X < wall.MinX - faceMatchTolerance || point.X > wall.MaxX + faceMatchTolerance ||
                point.Y < wall.MinY - faceMatchTolerance || point.Y > wall.MaxY + faceMatchTolerance) continue;
            var projection = SafeProject(curve, new XYZ(point.X, point.Y, curve.GetEndPoint(0).Z));
            // The envelope face must actually lie at the curtain wall, not
            // merely somewhere near it.  In the demo all valid faces are
            // within 0..10 mm; a 100 mm cap still covers wall-line offsets
            // while rejecting nearby unrelated room faces.
            if (projection == null || projection.Distance > faceMatchTolerance) continue;
            // Curve.Project may return a point on the unbounded extension
            // of a wall axis.  A room face beside that extension is not an
            // actual curtain-wall junction and must not generate cutoffs.
            var p0 = curve.GetEndParameter(0);
            var p1 = curve.GetEndParameter(1);
            if (projection.Parameter < Math.Min(p0, p1) - 1e-8 ||
                projection.Parameter > Math.Max(p0, p1) + 1e-8) continue;
            var direction = curve.ComputeDerivatives(projection.Parameter, false).BasisX;
            var flatDirection = new XYZ(direction.X, direction.Y, 0);
            var flatNormal = new XYZ(normal.X, normal.Y, 0);
            if (flatDirection.GetLength() < 1e-8 || flatNormal.GetLength() < 1e-8) continue;
            if (Math.Abs(flatDirection.Normalize().DotProduct(flatNormal.Normalize())) >= 0.05) continue;
            if (projection.Distance >= bestDistance) continue;
            best = wall;
            bestDistance = projection.Distance;
        }
        return best == null ? null : Tuple.Create(best, bestDistance);
    }

    private static string? ParameterText(Element? element, string name)
    {
        var parameter = element?.LookupParameter(name);
        if (parameter == null) return null;
        return parameter.AsString() ?? parameter.AsValueString();
    }

    /// <summary>Id источника из комментария экземпляра отсечки (<c>source=&lt;id&gt;|</c>); пусто — не найден.</summary>
    private static List<long> SourceIdsFromComment(FamilyInstance instance)
    {
        var comment = instance.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() ?? string.Empty;
        var marker = "source=";
        var start = comment.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return new List<long>();
        start += marker.Length;
        var end = comment.IndexOf('|', start);
        if (end < 0) end = comment.Length;
        var result = new List<long>();
        foreach (var part in comment.Substring(start, end - start).Split(new[] { ';', ',' },
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (long.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                result.Add(id);
            }
        }

        return result;
    }

    /// <summary>
    ///     Склеивает соседние коллинеарные горизонтальные отрезки этажа в одну линию: соседние
    ///     помещения дают общий контур фасада, и без склейки линия состоит из десятков отдельных
    ///     элементов. Допуск склейки — зазор 1 м, отклонение по высоте/от прямой 60 мм, направление
    ///     не хуже 0,9995 (≈1,8°): фасадные панели с небольшим уступом склеиваются, разнонаправленные
    ///     участки — нет.
    /// </summary>
    internal static void MergeInternalHorizontalSegments(FindResult result)
    {
        var mergeGap = 1000.0 / 304.8;
        var zTolerance = 60.0 / 304.8;
        var lineTolerance = 60.0 / 304.8;
        const double minDot = 0.9995;
        var changed = true;
        while (changed)
        {
            changed = false;
            var horizontal = result.Segments
                .Where(x => x.Kind == "horizontal_bottom" || x.Kind == "horizontal_top").ToList();
            for (var i = 0; i < horizontal.Count && !changed; i++)
            {
                for (var j = i + 1; j < horizontal.Count && !changed; j++)
                {
                    var a = horizontal[i];
                    var b = horizontal[j];
                    if (a.Kind != b.Kind) continue;
                    if (a.Line is not Line lineA || b.Line is not Line lineB) continue;
                    var origin = lineA.GetEndPoint(0);
                    if (Math.Abs(origin.Z - lineB.GetEndPoint(0).Z) > zTolerance) continue;
                    var direction = lineA.Direction.Normalize();
                    if (Math.Abs(direction.DotProduct(lineB.Direction.Normalize())) < minDot) continue;
                    Func<XYZ, double> perpendicular = point => (point - origin).CrossProduct(direction).GetLength();
                    if (perpendicular(lineB.GetEndPoint(0)) > lineTolerance ||
                        perpendicular(lineB.GetEndPoint(1)) > lineTolerance) continue;

                    var aValues = new[] { 0.0, (lineA.GetEndPoint(1) - origin).DotProduct(direction) };
                    var bValues = new[]
                    {
                        (lineB.GetEndPoint(0) - origin).DotProduct(direction),
                        (lineB.GetEndPoint(1) - origin).DotProduct(direction)
                    };
                    var aMin = aValues.Min();
                    var aMax = aValues.Max();
                    var bMin = bValues.Min();
                    var bMax = bValues.Max();
                    var gap = bMin > aMax ? bMin - aMax : aMin > bMax ? aMin - bMax : 0.0;
                    if (gap > mergeGap) continue;

                    var min = Math.Min(aMin, bMin);
                    var max = Math.Max(aMax, bMax);
                    a.Line = Line.CreateBound(origin + direction.Multiply(min), origin + direction.Multiply(max));
                    a.MergedSourceIds.Add(b.EnvelopeSourceId);
                    if (b.SourceId != b.EnvelopeSourceId) a.MergedSourceIds.Add(b.SourceId);
                    a.MergedSourceIds.AddRange(b.MergedSourceIds);
                    result.Segments.Remove(b);
                    result.Exclude("horizontal_merged_across_rooms");
                    changed = true;
                }
            }
        }
    }

    /// <summary>
    ///     Комментарии фасада из настройки: список значений через «;»/«,». Сравнивается параметр
    ///     «Комментарии» стены/витража; такие фасады не участвуют ни во внутренней, ни во внешней
    ///     отсечке.
    /// </summary>
    internal static IReadOnlyList<string> ParseExcludedFacadeComments(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0) return Array.Empty<string>();
        return text.Split(CutoffDefaults.ExcludedFacadeCommentSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Исключён ли фасад по комментарию (параметр «Комментарии» стены/витража).</summary>
    internal static bool IsExcludedFacadeComment(Element element, IReadOnlyList<string> excludedComments)
    {
        if (excludedComments.Count == 0) return false;
        var comment = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString();
        var value = (comment ?? string.Empty).Trim();
        if (value.Length == 0) return false;
        return excludedComments.Any(x => string.Equals(value, x, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Опускает верхние горизонтальные отрезки к фактическому низу перекрытия: объём помещения
    ///     иногда заходит в плиту (верх помещения выше низа перекрытия), и линия «верх» иначе
    ///     оказывается внутри перекрытия. Отрезок проверяется в нескольких точках: луч вверх ищет низ
    ///     перекрытия, берётся преобладающее (по большинству точек) расхождение 5..800 мм, и линия
    ///     опускается на него целиком. Так длинная склеенная линия, часть которой проходит над
    ///     проёмом в плите, всё равно встаёт под плиту на тех участках, где перекрытие есть.
    /// </summary>
    /// <param name="result">Найденные отрезки этажа (изменяются на месте).</param>
    /// <param name="slabs">Индекс перекрытий документа, построенный на прогон.</param>
    internal static void LowerHorizontalTopsToSlabUnderside(FindResult result, OverheadSlabIndex slabs)
    {
        if (slabs.SolidCount == 0) return;

        var minShift = 5.0 / 304.8;
        var maxShift = 800.0 / 304.8;
        var sampleStep = 2000.0 / 304.8;
        var adjusted = 0;
        foreach (var segment in result.Segments)
        {
            if (segment.Kind != "horizontal_top" || segment.Line is not Line line) continue;
            var start = line.GetEndPoint(0);
            var end = line.GetEndPoint(1);
            var z = (start.Z + end.Z) / 2.0;
            var samples = Math.Max(3, Math.Min(16, (int)Math.Round(line.Length / sampleStep) + 1));
            var shifts = new List<double>();
            for (var index = 0; index < samples; index++)
            {
                var point = line.Evaluate((double)index / (samples - 1), true);
                var found = slabs.FindUnderside(point, z - maxShift);
                if (found is null) continue;
                var delta = z - found.Value.Z;
                if (delta > minShift && delta <= maxShift) shifts.Add(delta);
            }

            if (shifts.Count == 0) continue;

            // Преобладающее расхождение с точностью 10 мм; при равенстве берём большее опускание,
            // чтобы линия гарантированно оказалась под плитой.
            var shiftMm = shifts.Select(value => Math.Round(value * 304.8 / 10.0) * 10.0)
                .GroupBy(value => value)
                .OrderByDescending(group => group.Count())
                .ThenByDescending(group => group.Key)
                .First().Key;
            var shift = shiftMm / 304.8;
            segment.Line = Line.CreateBound(new XYZ(start.X, start.Y, start.Z - shift),
                new XYZ(end.X, end.Y, end.Z - shift));
            adjusted++;
        }

        if (adjusted > 0) result.Excluded["horizontal_top_lowered_to_slab"] = adjusted;
    }

    /// <summary>Фасадная стена: витраж или стена с кодом классификатора фасада (как в источнике).</summary>
    private static bool IsFacadeWall(Document doc, Wall wall)
    {
        if (wall.WallType is not null && wall.WallType.Kind == WallKind.Curtain) return true;
        var code = ParameterText(wall, ClassifierCodeParameterName);
        if (string.IsNullOrWhiteSpace(code))
            code = ParameterText(doc.GetElement(wall.GetTypeId()), ClassifierCodeParameterName);
        return !string.IsNullOrWhiteSpace(code)
               && code!.Trim().StartsWith("11.01.01.01", StringComparison.OrdinalIgnoreCase);
    }

    private static string Key(XYZ a, XYZ b)
    {
        Func<XYZ, string> point = p => string.Join(",", new[] {
                Math.Round(p.X * 304.8, 0), Math.Round(p.Y * 304.8, 0), Math.Round(p.Z * 304.8, 0)
            });
        var first = point(a);
        var second = point(b);
        return string.CompareOrdinal(first, second) <= 0 ? first + "|" + second : second + "|" + first;
    }

    private static string Key(Curve curve)
    {
        var endKey = Key(curve.GetEndPoint(0), curve.GetEndPoint(1));
        var mid = curve.Evaluate(0.5, true);
        return endKey + "|m=" + Math.Round(mid.X * 304.8, 0) + "," + Math.Round(mid.Y * 304.8, 0) + "," +
            Math.Round(mid.Z * 304.8, 0) + "|l=" + Math.Round(curve.Length * 304.8, 0);
    }

    private static string PlanKey(Curve curve)
    {
        Func<XYZ, string> point = p => Math.Round(p.X * 304.8, 0) + "," + Math.Round(p.Y * 304.8, 0);
        var first = point(curve.GetEndPoint(0));
        var second = point(curve.GetEndPoint(1));
        var ends = string.CompareOrdinal(first, second) <= 0 ? first + "|" + second : second + "|" + first;
        var mid = curve.Evaluate(0.5, true);
        return ends + "|m=" + Math.Round(mid.X * 304.8, 0) + "," + Math.Round(mid.Y * 304.8, 0) +
            "|l=" + Math.Round(curve.Length * 304.8, 0);
    }

    private static IEnumerable<Curve> Curves(EdgeArray loop)
    {
        foreach (Edge edge in loop)
        {
            var curve = edge.AsCurve();
            if (curve is null) continue;
            if (curve is Line || curve is Arc) { yield return curve.Clone(); continue; }
            var points = curve.Tessellate();
            for (var i = 0; i < points.Count - 1; i++)
                if (points[i].DistanceTo(points[i + 1]) > 1e-7)
                    yield return Line.CreateBound(points[i], points[i + 1]);
        }
    }

    /// <summary>
    ///     Форма объёма помещения для анализа. У DirectShape с mesh-геометрией солидов нет — берётся
    ///     тело помещения (spatial element geometry) по RoomId из комментария или ApplicationDataId,
    ///     поэтому объёмы, созданные прежней редакцией и плагином, читаются одинаково.
    /// </summary>
    private static List<Solid> SourceSolids(Document doc, Element element)
    {
        var options = new Options { DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false, ComputeReferences = false };
        var solids = Solids(element.get_Geometry(options)).ToList();
        if (solids.Count > 0) return solids;

        var directShape = element as DirectShape;
        if (directShape is null) return solids;
        if (!RoomVolumeRules.IsOwnApplicationId(directShape.ApplicationId)) return solids;

        var room = RoomOfVolume(doc, directShape);
        if (room is null) return solids;

        try
        {
            var calculator = new SpatialElementGeometryCalculator(doc);
            var roomSolid = calculator.CalculateSpatialElementGeometry(room).GetGeometry();
            if (roomSolid is not null && roomSolid.Volume > 1e-9) solids.Add(roomSolid);
        }
        catch (Exception)
        {
            // Помещение без замкнутого контура/солида сюда попадает — грань объёма не строится,
            // вызывающий код увидит 0 граней и сообщит об этом в отчёте.
        }

        return solids;
    }

    /// <summary>Помещение 3D-объёма: по ApplicationDataId (UniqueId) или по RoomId из комментария.</summary>
    private static Room? RoomOfVolume(Document doc, DirectShape directShape)
    {
        if (!string.IsNullOrWhiteSpace(directShape.ApplicationDataId))
        {
            try
            {
                if (doc.GetElement(directShape.ApplicationDataId) is Room roomByUniqueId) return roomByUniqueId;
            }
            catch (Exception)
            {
                // UniqueId чужого документа/несуществующего элемента — идём к RoomId из комментария.
            }
        }

        var roomId = RoomIdFromComment(directShape);
        return ElementIdCompat.TryCreate(roomId, out var elementId) && elementId is not null
            ? doc.GetElement(elementId) as Room
            : null;
    }

    private static List<FaceSpec> FacadeFaces(Document doc, IEnumerable<Element> sources, List<FacadeWallSpec> curtainWalls, double tolerance)
    {
        var result = new List<FaceSpec>();
        foreach (var element in sources)
        {
            var sourceSolids = SourceSolids(doc, element);
            foreach (var solid in sourceSolids)
                foreach (Face face in solid.Faces)
                {
                    var normal = Normal(face);
                    if (Math.Abs(normal.Z) > 0.01) continue;
                    var center = Midpoint(face);
                    var match = NearestCurtainWall(curtainWalls, center, normal, tolerance);
                    if (match == null) continue;
                    EdgeArray? largest = null;
                    double longest = -1;
                    foreach (EdgeArray loop in face.EdgeLoops)
                    {
                        var length = loop.Cast<Edge>().Sum(edge => edge.AsCurve().Length);
                        if (length > longest) { longest = length; largest = loop; }
                    }
                    if (largest != null) result.Add(new FaceSpec
                    {
                        SourceId = ElementIdCompat.ToLong(element.Id),
                        SourceElement = element,
                        Wall = match.Item1,
                        Normal = normal,
                        Center = center,
                        Boundary = Curves(largest).ToList(),
                        MatchDistance = match.Item2
                    });
                }
        }
        return result;
    }

    private static double DistanceToBox2D(XYZ point, BoundingBoxXYZ box)
    {
        var dx = Math.Max(Math.Max(box.Min.X - point.X, 0), point.X - box.Max.X);
        var dy = Math.Max(Math.Max(box.Min.Y - point.Y, 0), point.Y - box.Max.Y);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static bool InsideFacadeColumn(XYZ point, FacadeWallSpec wall, IEnumerable<Element> columns, double tolerance)
    {
        var wallCurve = wall.Curve;
        if (wallCurve == null) return false;
        foreach (var column in columns)
        {
            var box = column.get_BoundingBox(null);
            if (box == null || point.Z < box.Min.Z - tolerance || point.Z > box.Max.Z + tolerance) continue;
            if (DistanceToBox2D(point, box) > tolerance) continue;
            var center = new XYZ((box.Min.X + box.Max.X) / 2.0, (box.Min.Y + box.Max.Y) / 2.0, wallCurve.GetEndPoint(0).Z);
            var projection = SafeProject(wallCurve, center);
            var radius = Math.Sqrt(Math.Pow(box.Max.X - box.Min.X, 2) + Math.Pow(box.Max.Y - box.Min.Y, 2)) / 2.0;
            if (projection != null && projection.Distance <= radius + tolerance) return true;
        }
        return false;
    }

    private static bool OnStructuralColumnSurface(FaceSpec face, IEnumerable<Element> columns, double tolerance)
    {
        foreach (var column in columns)
        {
            var box = column.get_BoundingBox(null);
            if (box == null || face.Center.Z < box.Min.Z - tolerance || face.Center.Z > box.Max.Z + tolerance) continue;
            if (DistanceToBox2D(face.Center, box) <= tolerance) return true;
        }
        return false;
    }

    private static bool NearOpaqueBoundary(XYZ point, IEnumerable<Wall> walls, double tolerance)
    {
        foreach (var wall in walls)
        {
            var box = wall.get_BoundingBox(null);
            if (box != null && point.Z >= box.Min.Z - tolerance && point.Z <= box.Max.Z + tolerance && DistanceToBox2D(point, box) <= tolerance)
                return true;
        }
        return false;
    }

    private static XYZ FlatUnit(XYZ value)
    {
        var flat = new XYZ(value.X, value.Y, 0);
        return flat.GetLength() < 1e-8 ? XYZ.Zero : flat.Normalize();
    }

    private static void AddSegment(FindResult result, HashSet<string> seen, Segment segment)
    {
        if (seen.Add(Key(segment.Line))) result.Segments.Add(segment);
    }

    private static void ConsolidateHorizontalFragments(FindResult result)
    {
        var minLength = 10.0 / 304.8;
        var targetLength = 100.0 / 304.8;
        var maxLength = 300.0 / 304.8;
        var joinTolerance = 10.0 / 304.8;
        foreach (var segment in result.Segments.Where(x =>
            (x.Kind == "horizontal_bottom" || x.Kind == "horizontal_top") &&
            x.Line is Arc && x.Line.Length < minLength).ToList())
        {
            var a = segment.Line.GetEndPoint(0); var b = segment.Line.GetEndPoint(1);
            if (a.DistanceTo(b) > 0.1 / 304.8) segment.Line = Line.CreateBound(a, b);
            else { result.Segments.Remove(segment); result.Exclude("horizontal_fragment_too_short"); }
        }
        var horizontals = result.Segments.Where(x => (x.Kind == "horizontal_bottom" || x.Kind == "horizontal_top") && x.Line is Line)
            .GroupBy(x => x.SourceId + ":" + x.Kind + ":" + Math.Round(x.Line.GetEndPoint(0).Z * 304.8, 0)).ToList();
        foreach (var group in horizontals)
        {
            var unused = new HashSet<Segment>(group);
            while (unused.Count > 0)
            {
                var seed = unused.OrderBy(x => x.Line.Length).First();
                unused.Remove(seed);
                if (seed.Line.Length >= minLength) continue;
                var chain = new List<Segment> { seed };
                var a = seed.Line.GetEndPoint(0);
                var b = seed.Line.GetEndPoint(1);
                var accumulated = seed.Line.Length;
                while (accumulated < targetLength)
                {
                    Segment? next = null;
                    bool extendAtA = false;
                    bool reverse = false;
                    foreach (var candidate in unused.Where(x => x.Line.Length < minLength))
                    {
                        var c0 = candidate.Line.GetEndPoint(0); var c1 = candidate.Line.GetEndPoint(1);
                        var options = new[] {
                                new { Distance = b.DistanceTo(c0), AtA = false, Reverse = false },
                                new { Distance = b.DistanceTo(c1), AtA = false, Reverse = true },
                                new { Distance = a.DistanceTo(c1), AtA = true, Reverse = false },
                                new { Distance = a.DistanceTo(c0), AtA = true, Reverse = true }
                            };
                        var best = options.OrderBy(x => x.Distance).First();
                        if (best.Distance > joinTolerance || accumulated + candidate.Line.Length > maxLength) continue;
                        var chainDirection = (b - a).Normalize();
                        var candidateDirection = candidate.Line.ComputeDerivatives(0.5, true).BasisX.Normalize();
                        if (Math.Abs(chainDirection.DotProduct(candidateDirection)) < 0.90) continue;
                        next = candidate; extendAtA = best.AtA; reverse = best.Reverse; break;
                    }
                    if (next == null) break;
                    unused.Remove(next); chain.Add(next); accumulated += next.Line.Length;
                    var n0 = next.Line.GetEndPoint(0); var n1 = next.Line.GetEndPoint(1);
                    if (extendAtA) a = reverse ? n1 : n0;
                    else b = reverse ? n0 : n1;
                }
                foreach (var item in chain) result.Segments.Remove(item);
                if (chain.Count > 1 && a.DistanceTo(b) >= minLength)
                {
                    seed.Line = Line.CreateBound(a, b);
                    result.Segments.Add(seed);
                    result.Exclude("horizontal_fragments_merged");
                }
                else result.Exclude("horizontal_fragment_too_short");
            }
        }
    }

    private static void RebuildHorizontalOnFacadeCurves(FindResult result, List<FaceSpec> faces)
    {
        var minLength = 10.0 / 304.8;
        var joinGap = 20.0 / 304.8;
        var horizontalGroups = result.Segments
            .Where(x => x.Kind == "horizontal_bottom" || x.Kind == "horizontal_top")
            .GroupBy(x => x.SourceId + ":" + x.WallId + ":" + x.Kind + ":" +
                Math.Round(x.Line.GetEndPoint(0).Z * 304.8, 0)).ToList();
        foreach (var group in horizontalGroups)
        {
            // Preserve genuine curved edges of the room envelope.  Revit can
            // host curved framing on them directly; projecting them back to a
            // faceted curtain-wall axis would turn the arc into many chords.
            var items = group.Where(x => !(x.Line is Arc)).ToList();
            if (items.Count == 0) continue;
            if (items.Count == 1 && items[0].Line.Length >= minLength) continue;
            var face = faces.FirstOrDefault(x => x.SourceId == items[0].SourceId && x.Wall.Id == items[0].WallId);
            var wallCurve = face?.Wall.Curve;
            if (wallCurve == null) continue;
            var intervals = new List<Tuple<double, double, Segment>>();
            foreach (var item in items)
            {
                var p0 = item.Line.GetEndPoint(0); var p1 = item.Line.GetEndPoint(1);
                var a = SafeProject(wallCurve, new XYZ(p0.X, p0.Y, wallCurve.GetEndPoint(0).Z));
                var b = SafeProject(wallCurve, new XYZ(p1.X, p1.Y, wallCurve.GetEndPoint(0).Z));
                if (a != null && b != null)
                    intervals.Add(Tuple.Create(Math.Min(a.Parameter, b.Parameter), Math.Max(a.Parameter, b.Parameter), item));
            }
            if (intervals.Count == 0) continue;

            // A room may touch the same curtain-wall curve in more than one disconnected place.
            // Rebuild only continuous parameter intervals; never bridge the gaps between them.
            var clusters = new List<List<Tuple<double, double, Segment>>>();
            foreach (var interval in intervals.OrderBy(x => x.Item1))
            {
                if (clusters.Count == 0) { clusters.Add(new List<Tuple<double, double, Segment>> { interval }); continue; }
                var current = clusters.Last();
                var currentMax = current.Max(x => x.Item2);
                double gap;
                try { gap = wallCurve.Evaluate(currentMax, false).DistanceTo(wallCurve.Evaluate(interval.Item1, false)); }
                catch { gap = double.MaxValue; }
                if (interval.Item1 <= currentMax + 1e-8 || gap <= joinGap) current.Add(interval);
                else clusters.Add(new List<Tuple<double, double, Segment>> { interval });
            }

            foreach (var interval in intervals) result.Segments.Remove(interval.Item3);
            foreach (var cluster in clusters)
            {
                var rebuilt = wallCurve.Clone();
                try { rebuilt.MakeBound(cluster.Min(x => x.Item1), cluster.Max(x => x.Item2)); }
                catch
                {
                    foreach (var interval in cluster) result.Segments.Add(interval.Item3);
                    continue;
                }
                var prototype = cluster[0].Item3;
                var targetZ = prototype.Line.GetEndPoint(0).Z;
                rebuilt = rebuilt.CreateTransformed(Transform.CreateTranslation(
                    new XYZ(0, 0, targetZ - rebuilt.GetEndPoint(0).Z)));
                if (rebuilt.Length >= minLength)
                {
                    prototype.Line = rebuilt;
                    result.Segments.Add(prototype);
                    if (cluster.Count > 1) result.Exclude("horizontal_facade_fragments_rebuilt");
                }
                else result.Exclude("horizontal_fragment_too_short");
            }
        }
    }

    /// <summary>
    ///     Доля «тела объёма» в 2-миллиметровом пробнике вокруг точки: чем ближе точка к телу
    ///     помещения, тем больше счёт. Так выбирается квадрант, в который повёрнуто сечение.
    /// </summary>
    private static double InsideScore(Element? envelope, XYZ point)
    {
        if (envelope is null) return 0;
        var half = 1.0 / 304.8;
        var direction = new XYZ(1.0, 0.371, 0.137).Normalize();
        var probe = Line.CreateBound(point - direction.Multiply(half), point + direction.Multiply(half));
        var options = new SolidCurveIntersectionOptions();
        double score = 0;
        try
        {
            foreach (var solid in Solids(envelope.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine })))
            {
                var intersection = solid.IntersectWithCurve(probe, options);
                for (var i = 0; i < intersection.SegmentCount; i++) score += intersection.GetCurveSegment(i).Length;
            }
        }
        finally
        {
            options.Dispose();
        }
        return score;
    }

    private static void CorrectInteriorQuadrant(Segment segment)
    {
        var a = segment.InwardA.Normalize();
        var b = segment.InwardB.Normalize();
        var midpoint = segment.Line.Evaluate(0.5, true);
        var probeDistance = 30.0 / 304.8;
        var choices = new[]
        {
                Tuple.Create(1.0, 1.0), Tuple.Create(1.0, -1.0),
                Tuple.Create(-1.0, 1.0), Tuple.Create(-1.0, -1.0)
            };
        var scored = choices.Select(x => new
        {
            Choice = x,
            Score = InsideScore(segment.EnvelopeElement,
                midpoint + a.Multiply(x.Item1 * probeDistance) + b.Multiply(x.Item2 * probeDistance))
        }).ToList();
        segment.InteriorScores = string.Join("/", scored.Select(x =>
            (x.Choice.Item1 > 0 ? "+" : "-") + (x.Choice.Item2 > 0 ? "+" : "-") + "=" +
            Math.Round(x.Score * 304.8, 1)));
        var best = scored.OrderByDescending(x => x.Score).First().Choice;
        segment.InwardA = a.Multiply(best.Item1);
        segment.InwardB = b.Multiply(best.Item2);
    }

    private static void AddColumnSegments(FindResult result, HashSet<string> seen, List<FaceSpec> faces,
        IEnumerable<Element> columns, double tolerance)
    {
        var options = new Options { DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false, ComputeReferences = false };
        foreach (var wallGroup in faces.GroupBy(x => x.Wall.Id))
        {
            var wall = wallGroup.First().Wall;
            var wallCurve = wall.Curve;
            if (wallCurve == null) continue;
            var tangent = FlatUnit(wallCurve.GetEndPoint(1) - wallCurve.GetEndPoint(0));
            var inward = wallGroup.Select(x => FlatUnit(x.Normal.Negate())).FirstOrDefault(x => x.GetLength() > 0);
            if (tangent.GetLength() < 1e-8 || inward == null || inward.GetLength() < 1e-8) continue;
            var elementsBySource = wallGroup
                .GroupBy(face => face.SourceId)
                .ToDictionary(group => group.Key, group => group.First().SourceElement);
            var facadeRanges = wallGroup.Select(x => new
            {
                SourceId = x.SourceId,
                Min = x.Boundary.SelectMany(line => new[] { line.GetEndPoint(0).Z, line.GetEndPoint(1).Z }).Min(),
                Max = x.Boundary.SelectMany(line => new[] { line.GetEndPoint(0).Z, line.GetEndPoint(1).Z }).Max()
            }).ToList();
            foreach (var column in columns)
            {
                var box = column.get_BoundingBox(null);
                if (box == null || !facadeRanges.Any(r => box.Max.Z > r.Min + 1e-6 && box.Min.Z < r.Max - 1e-6)) continue;
                var center = new XYZ((box.Min.X + box.Max.X) / 2.0, (box.Min.Y + box.Max.Y) / 2.0, 0);
                var projection = SafeProject(wallCurve, new XYZ(center.X, center.Y, wallCurve.GetEndPoint(0).Z));
                var radius = Math.Sqrt(Math.Pow(box.Max.X - box.Min.X, 2) + Math.Pow(box.Max.Y - box.Min.Y, 2)) / 2.0;
                if (projection == null || projection.Distance > radius + tolerance) continue;
                foreach (var solid in Solids(column.get_Geometry(options)))
                    foreach (Edge edge in solid.Edges)
                    {
                        var line = edge.AsCurve() as Line;
                        if (line == null || Math.Abs(Math.Abs(line.Direction.Z) - 1.0) > 0.01) continue;
                        var edgePoint = line.Evaluate(0.5, true);
                        var edgeProjection = SafeProject(wallCurve, new XYZ(edgePoint.X, edgePoint.Y, wallCurve.GetEndPoint(0).Z));
                        if (edgeProjection == null || edgeProjection.Distance > tolerance) continue;
                        foreach (var range in facadeRanges)
                        {
                            var z0 = Math.Max(Math.Min(line.GetEndPoint(0).Z, line.GetEndPoint(1).Z), range.Min);
                            var z1 = Math.Min(Math.Max(line.GetEndPoint(0).Z, line.GetEndPoint(1).Z), range.Max);
                            if (z1 - z0 < 1e-6) continue;
                            var path = Line.CreateBound(new XYZ(edgePoint.X, edgePoint.Y, z0), new XYZ(edgePoint.X, edgePoint.Y, z1));
                            var along = new XYZ(edgePoint.X - center.X, edgePoint.Y - center.Y, 0).DotProduct(tangent);
                            AddSegment(result, seen, new Segment
                            {
                                SourceId = ElementIdCompat.ToLong(column.Id),
                                EnvelopeSourceId = range.SourceId,
                                EnvelopeElement = elementsBySource.TryGetValue(range.SourceId, out var envelopeElement)
                                    ? envelopeElement
                                    : null,
                                WallId = wall.Id,
                                Line = path,
                                InwardA = inward,
                                InwardB = along < 0 ? tangent.Negate() : tangent,
                                Kind = "vertical_column_curtain"
                            });
                        }
                    }
            }
        }
    }

    /// <summary>
    ///     Ищет оси внутренней отсечки по вертикальным граням объёмов-источников, прижатым к
    ///     фасадным стенам. Контекст документа (стены, витражи, колонны, уровни) собирается один раз
    ///     на прогон и передаётся сюда готовым: цикл по этажам не перечитывает документ.
    /// </summary>
    /// <param name="doc">Документ модели.</param>
    /// <param name="sources">Объёмы-источники (контекст этажа: предыдущий + текущий).</param>
    /// <param name="wallTolerance">Допуск «грань объёма ↔ ось витража», футы.</param>
    /// <param name="supportTolerance">Допуск «вертикаль ↔ глухая стена/колонна», футы.</param>
    /// <param name="deduplicateInterstory">Убирать дубль «верх нижнего помещения = низ верхнего».</param>
    /// <param name="context">Кэш контекста документа на прогон.</param>
    private static FindResult Find(Document doc, IEnumerable<Element> sources, double wallTolerance, double supportTolerance,
        bool deduplicateInterstory, CutoffContext context)
    {
        var columns = context.Columns;
        var sourceList = sources.ToList();
        var faces = FacadeFaces(doc, sourceList, context.CurtainWalls, wallTolerance);
        var columnSurfaceFaces = faces.Where(x => OnStructuralColumnSurface(x, columns, 10.0 / 304.8)).ToList();
        foreach (var face in columnSurfaceFaces) faces.Remove(face);
        var result = new FindResult { FacadeFaces = faces.Count };
        foreach (var face in faces)
        {
            result.FacesBySource.TryGetValue(face.SourceId, out var facesCount);
            result.FacesBySource[face.SourceId] = facesCount + 1;
        }

        foreach (var ignored in columnSurfaceFaces) result.Exclude("room_face_on_structural_column");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var verticalUses = faces.SelectMany(face => face.Boundary
                .Where(line => Math.Abs(Math.Abs(line.ComputeDerivatives(0.5, true).BasisX.Normalize().Z) - 1.0) < 0.01)
                .Select(line => face.SourceId + ":" + Key(line)))
            .GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count(), StringComparer.Ordinal);

        foreach (var face in faces)
            foreach (var line in face.Boundary)
            {
                var tangent = line.ComputeDerivatives(0.5, true).BasisX.Normalize();
                var horizontal = Math.Abs(tangent.Z) < 0.01 && Math.Abs(line.GetEndPoint(0).Z - line.GetEndPoint(1).Z) < 1e-5;
                var vertical = Math.Abs(Math.Abs(tangent.Z) - 1.0) < 0.01;
                if (!horizontal && !vertical) { result.Exclude("inclined_boundary"); continue; }
                var midpoint = line.Evaluate(0.5, true);
                if (horizontal)
                {
                    AddSegment(result, seen, new Segment
                    {
                        SourceId = face.SourceId,
                        EnvelopeSourceId = face.SourceId,
                        EnvelopeElement = face.SourceElement,
                        WallId = face.Wall.Id,
                        Line = line,
                        InwardA = FlatUnit(face.Normal.Negate()),
                        InwardB = midpoint.Z <= face.Center.Z ? XYZ.BasisZ : XYZ.BasisZ.Negate(),
                        Kind = midpoint.Z <= face.Center.Z ? "horizontal_bottom" : "horizontal_top",
                        WallDistance = face.MatchDistance
                    });
                    continue;
                }
                var useKey = face.SourceId + ":" + Key(line);
                if (verticalUses[useKey] > 1) { result.Exclude("curtain_to_curtain_corner"); continue; }
                if (InsideFacadeColumn(midpoint, face.Wall, columns, supportTolerance))
                { result.Exclude("room_edge_inside_column_span"); continue; }
                if (!NearOpaqueBoundary(midpoint, context.OpaqueWalls, supportTolerance))
                { result.Exclude("vertical_without_opaque_support"); continue; }
                var side = FlatUnit(face.Center - midpoint);
                if (side.GetLength() < 1e-8) { result.Exclude("vertical_side_undefined"); continue; }
                AddSegment(result, seen, new Segment
                {
                    SourceId = face.SourceId,
                    EnvelopeSourceId = face.SourceId,
                    EnvelopeElement = face.SourceElement,
                    WallId = face.Wall.Id,
                    Line = line,
                    InwardA = FlatUnit(face.Normal.Negate()),
                    InwardB = side,
                    Kind = "vertical_opaque_wall_curtain",
                    WallDistance = face.MatchDistance
                });
            }

        if (sourceList.Count > 0) AddColumnSegments(result, seen, faces, columns, supportTolerance);

        // At an interstorey slab the upper edge of the lower room and the
        // lower edge of the room above describe the same fire-cutoff node.
        // Keep the underside element and drop the duplicate above the slab.
        if (deduplicateInterstory)
        {
            var tops = result.Segments.Where(x => x.Kind == "horizontal_top")
                .GroupBy(x => PlanKey(x.Line)).ToDictionary(x => x.Key, x => x.ToList());
            var redundantBottoms = result.Segments.Where(x => x.Kind == "horizontal_bottom")
                .Where(bottom => tops.TryGetValue(PlanKey(bottom.Line), out var matches) && matches.Any(top =>
                {
                    var topZ = (top.Line.GetEndPoint(0).Z + top.Line.GetEndPoint(1).Z) / 2.0;
                    var bottomZ = (bottom.Line.GetEndPoint(0).Z + bottom.Line.GetEndPoint(1).Z) / 2.0;
                    var gap = bottomZ - topZ;
                    return gap > 1.0 / 304.8 && gap <= 500.0 / 304.8;
                })).ToList();
            foreach (var redundant in redundantBottoms)
            {
                result.Segments.Remove(redundant);
                result.Exclude("interstorey_horizontal_overlap");
            }
        }
        RebuildHorizontalOnFacadeCurves(result, faces);
        ConsolidateHorizontalFragments(result);
        foreach (var segment in result.Segments) CorrectInteriorQuadrant(segment);
        return result;
    }

}
