using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.Cutoff.Core.Settings;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Внешняя отсечка: контур (периметр) витражей. Витраж — элемент, у типа которого параметр
///     «Код по классификатору» содержит код фасада; контур берётся по внешней грани элемента
///     (панели, витражные системы, семейства) или по его оси (стены) и смещается наружу от здания,
///     чтобы отсечка стояла с внешней стороны.
/// </summary>
/// <remarks>
///     <para>
///         Ось отсечки — не ось стены, а смещённый наружу контур: низ, верх и вертикальные торцы
///         витража. Профиль центрирован, поэтому смещение = половина профиля + зазор из настроек,
///         для стены — ещё и половина её толщины. Оси соседних витражей склеиваются в одну линию,
///         а совпадающие торцы удаляются, чтобы визуально непрерывный контур был одним элементом.
///     </para>
///     <para>
///         Внешняя сторона определяется по помещениям текущего документа (помещения есть только с
///         внутренней стороны); если помещений нет, используется центр здания; для стен — штатное
///         направление наружной стороны стены (<see cref="Wall.Orientation" />). Если сторону
///         определить не удалось, контур смещается по нормали грани, а число таких витражей уходит
///         в сообщения операции.
///     </para>
/// </remarks>
internal static partial class CutoffFramingCore
{
    /// <summary>Вид оси: низ контура витража.</summary>
    private const string ExternalKindBottom = "external_horizontal_bottom";

    /// <summary>Вид оси: верх контура витража.</summary>
    private const string ExternalKindTop = "external_horizontal_top";

    /// <summary>Вид оси: вертикальный торец контура витража.</summary>
    private const string ExternalKindVertical = "external_vertical";

    /// <summary>Вид оси: наклонное ребро контура витража.</summary>
    private const string ExternalKindSloped = "external_sloped";

    /// <summary>Предельное |Nz| нормали грани: фасадная грань — не горизонтальная (наклонные витражи допустимы).</summary>
    private const double ExternalFaceNormalZLimit = 0.5;

    /// <summary>Допуск горизонтальности ребра контура, мм.</summary>
    private const double ExternalHorizontalToleranceMm = 1.0;

    /// <summary>Допуск вертикальности ребра контура в плане, мм.</summary>
    private const double ExternalVerticalToleranceMm = 1.0;

    /// <summary>Минимальная длина оси отсечки, мм: короче — осколок контура.</summary>
    private const double ExternalMinSegmentMm = 10.0;

    /// <summary>Лучи от грани при поиске помещения с обеих сторон, мм.</summary>
    private static readonly double[] ExternalRoomProbeDistancesMm = { 300.0, 600.0, 1200.0 };

    /// <summary>Доли высоты элемента, на которых проверяются помещения.</summary>
    private static readonly double[] ExternalRoomProbeHeights = { 0.25, 0.5, 0.75 };

    /// <summary>Собирает витражи и их контуры: элементы-источники группируются по этажам в <see cref="ExternalFloor" />.</summary>
    /// <param name="project">Документ, в который строятся отсечки.</param>
    /// <param name="source">Документ-источник витражей: текущий документ или загруженная связь.</param>
    /// <param name="transform">Преобразование координат источника в координаты проекта.</param>
    /// <param name="linkName">Имя связи-источника; пусто для текущего документа.</param>
    /// <param name="codes">Коды классификатора фасада (проверка по вхождению).</param>
    /// <param name="excludedComments">Комментарии фасада, исключаемые из отсечек.</param>
    /// <param name="outsideOffsetFt">Отступ наружу: половина профиля + зазор из настроек, футы.</param>
    private static FacadeContourCollection CollectFacadeContours(Document project, Document source, Transform transform,
        string linkName, HashSet<string> codes, IReadOnlyList<string> excludedComments, double outsideOffsetFt,
        double insideOffsetFt)
    {
        var collection = new FacadeContourCollection();
        var typeIds = FacadeTypeIds(source, codes);
        var byInstanceCode = typeIds.Count == 0;
        var candidates = new List<Element>();
        foreach (var element in new FilteredElementCollector(source).WhereElementIsNotElementType().ToElements())
        {
            var typeMatch = typeIds.Contains(ElementIdCompat.ToLong(element.GetTypeId()));
            if (!typeMatch && !(byInstanceCode && MatchesFacadeCode(ParameterText(element, ClassifierCodeParameterName), codes)))
                continue;
            if (IsExcludedFacadeComment(element, excludedComments))
            {
                collection.ExcludedByComment++;
                continue;
            }

            if (IsOpeningOrMullion(element))
            {
                collection.ExcludedParts++;
                continue;
            }

            candidates.Add(element);
        }

        // Панель витража в составе стены-витража — часть этой стены, а не отдельный витраж: её контур
        // уже описывается контуром стены. Иначе на каждый витраж строится рамка каждой панели.
        var wallIds = new HashSet<long>();
        foreach (var element in candidates)
            if (element is Wall) wallIds.Add(ElementIdCompat.ToLong(element.Id));
        foreach (var element in candidates)
        {
            if (element is Panel panel && panel.Host is not null && wallIds.Contains(ElementIdCompat.ToLong(panel.Host.Id)))
            {
                collection.ExcludedParts++;
                continue;
            }

            var bounds = ProjectBounds(element, transform);
            if (bounds is null)
            {
                collection.WithoutGeometry++;
                continue;
            }

            var realId = ElementIdCompat.ToLong(element.Id);
            var linked = !ReferenceEquals(project, source);
            var spec = new FacadeSourceSpec
            {
                Element = element,
                RealId = realId,
                // У элемента связи id синтетический отрицательный, но стабильный между прогонами:
                // по нему фильтр этажей удаляет прежние отсечки (счётчик по порядку перебора сдвигался бы).
                Id = linked ? -realId : realId,
                Linked = linked,
                LinkName = linked ? linkName : string.Empty,
                MinZ = bounds.Min.Z,
                MaxZ = bounds.Max.Z,
                MinX = bounds.Min.X,
                MaxX = bounds.Max.X,
                MinY = bounds.Min.Y,
                MaxY = bounds.Max.Y,
                // Контур уходит внутрь витража, но не глубже половины его высоты — иначе нижняя и
                // верхняя линии поменяются местами на узком витраже.
                InsideOffsetFt = Math.Min(insideOffsetFt,
                    Math.Max(0.0, (bounds.Max.Z - bounds.Min.Z) * 0.5 - 1.0 / 304.8))
            };
            spec.Label = linked
                ? "«" + SanitizeCommentPart(linkName) + "»:Id" + realId
                : "Id" + realId;
            collection.Sources.Add(spec);
        }

        if (collection.Sources.Count == 0) return collection;
        var center = new XYZ(collection.Sources.Average(x => (x.MinX + x.MaxX) * 0.5),
            collection.Sources.Average(x => (x.MinY + x.MaxY) * 0.5), 0);
        foreach (var spec in collection.Sources) BuildFacadeContour(spec, project, transform, center, outsideOffsetFt);
        collection.WithoutContour = collection.Sources.Count(x => x.Contour.Count == 0);
        collection.OutwardUnknown = collection.Sources.Count(x => x.Contour.Count > 0 && !x.OutwardKnown);
        collection.FaceMode = collection.Sources.Count(x => x.ContourMode == "face");
        collection.AxisMode = collection.Sources.Count(x => x.ContourMode == "axis");
        return collection;
    }

    /// <summary>
    ///     Двери, окна и импосты с фасадным кодом — проёмы и части витража, а не сам витраж: контур
    ///     отсечки по ним не строится (окно/дверь уже описаны контуром стены-витража).
    /// </summary>
    private static bool IsOpeningOrMullion(Element element)
    {
        var categoryId = element.Category?.Id;
        if (categoryId is null) return false;
        var category = (BuiltInCategory)ElementIdCompat.ToLong(categoryId);
        return category is BuiltInCategory.OST_Doors or BuiltInCategory.OST_Windows
            or BuiltInCategory.OST_CurtainWallMullions;
    }

    /// <summary>Id типов-витражей документа-источника: в параметре типа «Код по классификатору» есть код фасада.</summary>
    private static HashSet<long> FacadeTypeIds(Document source, HashSet<string> codes)
    {
        var result = new HashSet<long>();
        foreach (var type in new FilteredElementCollector(source).WhereElementIsElementType().ToElements())
        {
            if (MatchesFacadeCode(ParameterText(type, ClassifierCodeParameterName), codes))
                result.Add(ElementIdCompat.ToLong(type.Id));
        }

        return result;
    }

    /// <summary>Есть ли в документе хотя бы один элемент, у типа которого код фасада (для выбора связи).</summary>
    private static bool HasFacadeElements(Document source, HashSet<string> codes)
    {
        var typeIds = FacadeTypeIds(source, codes);
        if (typeIds.Count == 0) return false;
        return new FilteredElementCollector(source).WhereElementIsNotElementType()
            .Any(element => typeIds.Contains(ElementIdCompat.ToLong(element.GetTypeId())));
    }

    /// <summary>Габарит элемента в координатах проекта: углы габарита переводятся преобразованием связи.</summary>
    private static BoundingBoxXYZ? ProjectBounds(Element element, Transform transform)
    {
        BoundingBoxXYZ? box;
        try
        {
            box = element.get_BoundingBox(null);
        }
        catch (Exception)
        {
            return null;
        }

        if (box is null) return null;
        var min = new XYZ(double.MaxValue, double.MaxValue, double.MaxValue);
        var max = new XYZ(double.MinValue, double.MinValue, double.MinValue);
        foreach (var x in new[] { box.Min.X, box.Max.X })
            foreach (var y in new[] { box.Min.Y, box.Max.Y })
                foreach (var z in new[] { box.Min.Z, box.Max.Z })
                {
                    var point = transform.OfPoint(box.Transform.OfPoint(new XYZ(x, y, z)));
                    min = new XYZ(Math.Min(min.X, point.X), Math.Min(min.Y, point.Y), Math.Min(min.Z, point.Z));
                    max = new XYZ(Math.Max(max.X, point.X), Math.Max(max.Y, point.Y), Math.Max(max.Z, point.Z));
                }

        return new BoundingBoxXYZ { Min = min, Max = max };
    }

    /// <summary>
    ///     Строит контур витража: у стены — по оси (низ, верх и торцы) с учётом её толщины, у
    ///     остальных элементов — по внешней грани. Если пригодной грани нет, используется ось
    ///     элемента (если она есть).
    /// </summary>
    private static void BuildFacadeContour(FacadeSourceSpec spec, Document project, Transform transform,
        XYZ buildingCenter, double outsideOffsetFt)
    {
        var element = spec.Element;
        if (element is null) return;

        // У стены (в том числе витража) LocationCurve — надёжная ось: грань витражной стены Revit
        // может отдать панелями, и контур «по грани» тогда опишет одну панель, а не витраж целиком.
        if (element is Wall { Location: LocationCurve { Curve: not null } })
        {
            BuildContourByAxis(spec, project, transform, buildingCenter, outsideOffsetFt);
            return;
        }

        BuildContourByFace(spec, project, transform, buildingCenter, outsideOffsetFt);
        if (spec.Contour.Count > 0) return;
        BuildContourByAxis(spec, project, transform, buildingCenter, outsideOffsetFt);
    }

    /// <summary>Собирает внешнюю грань элемента и её контур в координатах проекта.</summary>
    private static List<FacadeFaceCandidate> FacadeFaces(Element element, Transform transform)
    {
        var result = new List<FacadeFaceCandidate>();
        var minArea = CutoffDefaults.ExternalContourMinFaceAreaM2 * 10.763910416709722;
        GeometryElement? geometry;
        try
        {
            geometry = element.get_Geometry(new Options
            {
                DetailLevel = ViewDetailLevel.Fine,
                IncludeNonVisibleObjects = false
            });
        }
        catch (Exception)
        {
            return result;
        }

        if (geometry is null) return result;
        foreach (var solid in Solids(geometry))
        {
            FaceArray faces;
            try
            {
                faces = solid.Faces;
            }
            catch (Exception)
            {
                continue;
            }

            foreach (Face face in faces)
            {
                double area;
                try
                {
                    area = face.Area;
                }
                catch (Exception)
                {
                    continue;
                }

                if (area < minArea) continue;
                var outline = OuterLoop(face);
                if (outline is null || outline.Count == 0) continue;
                if (!OutlineIsLargeEnough(outline)) continue;
                var average = AveragePoint(outline);
                var projected = ProjectOnFace(face, average);
                if (projected is null) continue;
                var normal = FaceNormal(face, projected.Value.Uv);
                if (normal is null) continue;
                var projectedNormal = transform.OfVector(normal).Normalize();
                if (Math.Abs(projectedNormal.Z) > ExternalFaceNormalZLimit) continue;
                result.Add(new FacadeFaceCandidate
                {
                    Face = face,
                    Outline = outline,
                    Representative = transform.OfPoint(projected.Value.Point),
                    Normal = projectedNormal,
                    Area = area
                });
            }
        }

        if (result.Count == 0) return result;
        // Торцы стен и мелкие грани витража не должны участвовать в выборе: витраж — это его
        // большие фасадные грани. Оставляем грани, сопоставимые по площади с самой большой.
        var maxArea = result.Max(x => x.Area);
        return result.Where(x => x.Area >= maxArea * 0.25).ToList();
    }

    /// <summary>Внешний контур грани: самая длинная петля рёбер (внутренние — проёмы — не нужны).</summary>
    private static List<Curve>? OuterLoop(Face face)
    {
        try
        {
            var loops = face.GetEdgesAsCurveLoops();
            if (loops is null || loops.Count == 0) return null;
            List<Curve>? best = null;
            var bestLength = 0.0;
            foreach (var loop in loops)
            {
                var length = 0.0;
                var curves = new List<Curve>();
                foreach (Curve curve in loop)
                {
                    curves.Add(curve);
                    length += curve.Length;
                }

                if (length <= bestLength) continue;
                bestLength = length;
                best = curves;
            }

            return best;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Достаточно ли контур крупный, чтобы быть витражом, а не гранью импоста: вторая по величине
    ///     сторона габарита контура (для фасадной грани — меньшая сторона витража) должна быть не
    ///     меньше <see cref="CutoffDefaults.ExternalContourMinSideMm" />.
    /// </summary>
    private static bool OutlineIsLargeEnough(IReadOnlyCollection<Curve> outline)
    {
        var points = new List<XYZ>();
        foreach (var curve in outline)
        {
            try
            {
                points.Add(curve.GetEndPoint(0));
                points.Add(curve.GetEndPoint(1));
            }
            catch (Exception)
            {
                // Кривая без конечных точек не участвует в проверке размера.
            }
        }

        if (points.Count < 2) return false;
        var sizes = new[]
        {
            points.Max(point => point.X) - points.Min(point => point.X),
            points.Max(point => point.Y) - points.Min(point => point.Y),
            points.Max(point => point.Z) - points.Min(point => point.Z)
        }.OrderBy(size => size).ToArray();
        return sizes[1] * 304.8 >= CutoffDefaults.ExternalContourMinSideMm;
    }

    /// <summary>Средняя точка контура — для поиска нормали и помещения рядом с гранью.</summary>
    private static XYZ AveragePoint(IReadOnlyCollection<Curve> curves)
    {
        var points = new List<XYZ>();
        foreach (var curve in curves)
        {
            try
            {
                points.Add(curve.GetEndPoint(0));
                points.Add(curve.GetEndPoint(1));
                points.Add(curve.Evaluate(0.5, true));
            }
            catch (Exception)
            {
                // Кривая без геометрии — средняя точка считается по остальным.
            }
        }

        if (points.Count == 0) return XYZ.Zero;
        return new XYZ(points.Average(p => p.X), points.Average(p => p.Y), points.Average(p => p.Z));
    }

    /// <summary>Проекция точки на грань: точка на грани и её UV-координаты.</summary>
    private static (XYZ Point, UV Uv)? ProjectOnFace(Face face, XYZ point)
    {
        try
        {
            var result = face.Project(point);
            if (result?.UVPoint is null || result.XYZPoint is null) return null;
            return (result.XYZPoint, result.UVPoint);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Нормаль грани в UV-координатах; null — грань не отдаёт нормаль.</summary>
    private static XYZ? FaceNormal(Face face, UV uv)
    {
        try
        {
            var normal = face.ComputeNormal(uv);
            return normal is null || normal.GetLength() < 1e-9 ? null : normal.Normalize();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Выбирает внешнюю грань витража: по помещениям (с внешней стороны их нет), затем по
    ///     направлению от центра здания; иначе — самая большая грань с неизвестной стороной.
    /// </summary>
    private static FacadeFaceCandidate? ChooseExteriorFace(IReadOnlyList<FacadeFaceCandidate> faces, XYZ buildingCenter)
    {
        if (faces.Count == 0) return null;
        foreach (var face in faces.OrderByDescending(x => x.Area))
        {
            if (!face.RoomOnOppositeSide || face.RoomOnNormalSide) continue;
            face.OutwardKnown = true;
            return face;
        }

        var byCenter = faces
            .Select(face => new { Face = face, Score = PlanDot(face.Normal, face.Representative - buildingCenter) })
            .OrderByDescending(x => x.Score)
            .First();
        // Центр здания — догадка, а не подтверждение: такие витражи считаются «сторона не определена»
        // и попадают в предупреждение операции.
        if (byCenter.Score > 0.1) return byCenter.Face;

        return faces.OrderByDescending(x => x.Area).First();
    }

    /// <summary>Проверяет наличие помещений по обе стороны грани на нескольких отметках высоты.</summary>
    private static void ProbeFaceRooms(Document project, FacadeFaceCandidate candidate, FacadeSourceSpec spec)
    {
        var normal = new XYZ(candidate.Normal.X, candidate.Normal.Y, 0);
        if (normal.GetLength() < 1e-9) return;
        normal = normal.Normalize();
        var representative = candidate.Representative;
        foreach (var fraction in ExternalRoomProbeHeights)
        {
            var z = spec.MinZ + (spec.MaxZ - spec.MinZ) * fraction;
            foreach (var distanceMm in ExternalRoomProbeDistancesMm)
            {
                var distance = distanceMm / 304.8;
                if (!candidate.RoomOnNormalSide && RoomAtPoint(project, new XYZ(representative.X + normal.X * distance,
                        representative.Y + normal.Y * distance, z)) is not null)
                    candidate.RoomOnNormalSide = true;
                if (!candidate.RoomOnOppositeSide && RoomAtPoint(project, new XYZ(representative.X - normal.X * distance,
                        representative.Y - normal.Y * distance, z)) is not null)
                    candidate.RoomOnOppositeSide = true;
                if (candidate.RoomOnNormalSide && candidate.RoomOnOppositeSide) return;
            }
        }
    }

    /// <summary>Смещает ребро контура по нормали грани: линия, дуга или тесселированная полилиния.</summary>
    private static List<Curve> OffsetFaceEdge(Curve edge, Face face, Transform transform, XYZ faceNormal, double distance)
    {
        var result = new List<Curve>();
        if (edge is Line)
        {
            var a = OffsetPoint(edge.GetEndPoint(0), face, transform, faceNormal, distance);
            var b = OffsetPoint(edge.GetEndPoint(1), face, transform, faceNormal, distance);
            if (a.DistanceTo(b) * 304.8 >= ExternalMinSegmentMm) result.Add(Line.CreateBound(a, b));
            return result;
        }

        if (edge is Arc)
        {
            var a = OffsetPoint(edge.GetEndPoint(0), face, transform, faceNormal, distance);
            var b = OffsetPoint(edge.GetEndPoint(1), face, transform, faceNormal, distance);
            var mid = OffsetPoint(edge.Evaluate(0.5, true), face, transform, faceNormal, distance);
            try
            {
                if (a.DistanceTo(b) * 304.8 >= ExternalMinSegmentMm) result.Add(Arc.Create(a, b, mid));
                return result;
            }
            catch (Exception)
            {
                // Дуга после смещения не строится — ребро тесселируется ниже.
            }
        }

        List<XYZ> points;
        try
        {
            points = edge.Tessellate().ToList();
        }
        catch (Exception)
        {
            points = new List<XYZ> { edge.GetEndPoint(0), edge.GetEndPoint(1) };
        }

        var offsets = points.Select(point => OffsetPoint(point, face, transform, faceNormal, distance)).ToList();
        for (var index = 1; index < offsets.Count; index++)
        {
            if (offsets[index - 1].DistanceTo(offsets[index]) * 304.8 < ExternalMinSegmentMm) continue;
            result.Add(Line.CreateBound(offsets[index - 1], offsets[index]));
        }

        return result;
    }

    /// <summary>Точка ребра, смещённая по нормали грани в этой точке (для кривых граней нормаль переменная).</summary>
    private static XYZ OffsetPoint(XYZ sourcePoint, Face face, Transform transform, XYZ faceNormal, double distance)
    {
        var direction = faceNormal;
        var projected = ProjectOnFace(face, sourcePoint);
        if (projected is not null)
        {
            var normal = FaceNormal(face, projected.Value.Uv);
            if (normal is not null) direction = transform.OfVector(normal).Normalize();
        }

        return transform.OfPoint(sourcePoint) + direction.Multiply(distance);
    }

    /// <summary>Построение контура по внешней грани элемента (панели, витражные системы, семейства).</summary>
    private static void BuildContourByFace(FacadeSourceSpec spec, Document project, Transform transform,
        XYZ buildingCenter, double outsideOffsetFt)
    {
        var element = spec.Element;
        if (element is null) return;
        var candidates = FacadeFaces(element, transform);
        if (candidates.Count == 0) return;
        foreach (var candidate in candidates) ProbeFaceRooms(project, candidate, spec);
        var chosen = ChooseExteriorFace(candidates, buildingCenter);
        if (chosen is null) return;
        spec.ContourMode = "face";
        spec.OutwardKnown = chosen.OutwardKnown;
        // Профиль центрирован: чтобы его грань оказалась за внешней гранью витража, ось уходит наружу
        // на половину профиля плюс зазор из настроек.
        var distance = outsideOffsetFt + CutoffDefaults.ExternalSectionMm / 2.0 / 304.8;
        var midZ = (spec.MinZ + spec.MaxZ) * 0.5;
        foreach (var edge in chosen.Outline)
        {
            // Вертикальные рёбра грани — торцы витража; они добавляются позже, по концам собранных
            // линий контура этажа (иначе на каждом стыке панелей появляется лишний торец).
            if (IsVerticalCurve(edge)) continue;
            foreach (var curve in OffsetFaceEdge(edge, chosen.Face, transform, chosen.Normal, distance))
                AddContourSegment(spec, curve, midZ);
        }

        if (spec.Contour.Count == 0) spec.ContourMode = string.Empty;
    }

    /// <summary>Вертикальное ребро грани: изменение по Z есть, а в плане ребро не смещается.</summary>
    private static bool IsVerticalCurve(Curve curve)
    {
        try
        {
            var a = curve.GetEndPoint(0);
            var b = curve.GetEndPoint(1);
            var dz = Math.Abs(b.Z - a.Z) * 304.8;
            var dx = Math.Abs(b.X - a.X) * 304.8;
            var dy = Math.Abs(b.Y - a.Y) * 304.8;
            return dz >= ExternalMinSegmentMm && dx <= 5.0 && dy <= 5.0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Построение контура по оси элемента: низ и верх оси. Вертикальные торцы добавляются позже,
    ///     по концам собранных линий контура этажа: торцы ставятся на углах и концах контура, а не на
    ///     каждом стыке соседних витражей. Для стены отступ наружу включает половину её толщины —
    ///     отсечка должна оказаться за внешней гранью.
    /// </summary>
    private static void BuildContourByAxis(FacadeSourceSpec spec, Document project, Transform transform,
        XYZ buildingCenter, double outsideOffsetFt)
    {
        var element = spec.Element;
        if (element is null) return;
        if (element.Location is not LocationCurve location || location.Curve is null) return;
        var host = TransformCurve(location.Curve, transform);
        var mid = host.Evaluate(0.5, true);
        var tangent = host.ComputeDerivatives(0.5, true)?.BasisX;
        if (tangent is null) return;
        var planTangent = new XYZ(tangent.X, tangent.Y, 0);
        if (planTangent.GetLength() < 1e-9) return;
        planTangent = planTangent.Normalize();
        var candidateNormal = new XYZ(-planTangent.Y, planTangent.X, 0);
        var outward = ChooseOutwardPlanNormal(project, mid, candidateNormal, spec, buildingCenter, element, transform);
        if (outward is null) return;
        spec.ContourMode = "axis";
        spec.OutwardKnown = outward.Value.Known;
        var wallWidthOffset = element is Wall wall && wall.Width > 0 ? wall.Width * 0.5 : 0.0;
        var distance = outsideOffsetFt + wallWidthOffset + CutoffDefaults.ExternalSectionMm / 2.0 / 304.8;
        var midZ = (spec.MinZ + spec.MaxZ) * 0.5;
        var bottom = TransformCurve(host, Transform.CreateTranslation(XYZ.BasisZ.Multiply(spec.MinZ - mid.Z)));
        var top = TransformCurve(host, Transform.CreateTranslation(XYZ.BasisZ.Multiply(spec.MaxZ - mid.Z)));
        foreach (var curve in OffsetPlanCurve(bottom, outward.Value.Normal, distance)) AddContourSegment(spec, curve, midZ);
        foreach (var curve in OffsetPlanCurve(top, outward.Value.Normal, distance)) AddContourSegment(spec, curve, midZ);
        if (spec.Contour.Count == 0) spec.ContourMode = string.Empty;
    }

    /// <summary>
    ///     Направление наружу для оси элемента: по помещениям, для стены — по её наружной стороне,
    ///     иначе по направлению от центра здания.
    /// </summary>
    private static (XYZ Normal, bool Known)? ChooseOutwardPlanNormal(Document project, XYZ point,
        XYZ candidateNormal, FacadeSourceSpec spec, XYZ buildingCenter, Element element, Transform transform)
    {
        var plus = ProbesRoom(project, point, candidateNormal, spec);
        var minus = ProbesRoom(project, point, -candidateNormal, spec);
        if (minus && !plus) return (candidateNormal, true);
        if (plus && !minus) return (-candidateNormal, true);
        if (element is Wall wall)
        {
            try
            {
                var orientation = transform.OfVector(wall.Orientation);
                var plan = new XYZ(orientation.X, orientation.Y, 0);
                if (plan.GetLength() > 1e-9)
                {
                    plan = plan.Normalize();
                    return (plan.DotProduct(candidateNormal) >= 0 ? candidateNormal : -candidateNormal, true);
                }
            }
            catch (Exception)
            {
                // Наружная сторона стены недоступна — решаем по центру здания.
            }
        }

        var score = PlanDot(candidateNormal, point - buildingCenter);
        if (Math.Abs(score) < 1e-6) return null;
        return (score >= 0 ? candidateNormal : -candidateNormal, false);
    }

    /// <summary>Есть ли помещение на продолжении луча от точки в заданном направлении (в плане).</summary>
    private static bool ProbesRoom(Document project, XYZ point, XYZ direction, FacadeSourceSpec spec)
    {
        var plan = new XYZ(direction.X, direction.Y, 0);
        if (plan.GetLength() < 1e-9) return false;
        plan = plan.Normalize();
        foreach (var fraction in ExternalRoomProbeHeights)
        {
            var z = spec.MinZ + (spec.MaxZ - spec.MinZ) * fraction;
            foreach (var distanceMm in ExternalRoomProbeDistancesMm)
            {
                var distance = distanceMm / 304.8;
                if (RoomAtPoint(project, new XYZ(point.X + plan.X * distance, point.Y + plan.Y * distance, z)) is not null)
                    return true;
            }
        }

        return false;
    }

    /// <summary>Смещает кривую оси в плане: линия, дуга или тесселированная полилиния.</summary>
    private static List<Curve> OffsetPlanCurve(Curve curve, XYZ outwardAtMid, double distance)
    {
        var result = new List<Curve>();
        if (curve is Line)
        {
            var a = curve.GetEndPoint(0) + outwardAtMid.Multiply(distance);
            var b = curve.GetEndPoint(1) + outwardAtMid.Multiply(distance);
            if (a.DistanceTo(b) * 304.8 >= ExternalMinSegmentMm) result.Add(Line.CreateBound(a, b));
            return result;
        }

        if (curve is Arc)
        {
            var a = curve.GetEndPoint(0) + PlanNormalAt(curve, 0.0, outwardAtMid).Multiply(distance);
            var b = curve.GetEndPoint(1) + PlanNormalAt(curve, 1.0, outwardAtMid).Multiply(distance);
            var mid = curve.Evaluate(0.5, true) + PlanNormalAt(curve, 0.5, outwardAtMid).Multiply(distance);
            try
            {
                if (a.DistanceTo(b) * 304.8 >= ExternalMinSegmentMm) result.Add(Arc.Create(a, b, mid));
                return result;
            }
            catch (Exception)
            {
                // Дуга после смещения не строится — кривая тесселируется ниже.
            }
        }

        List<XYZ> points;
        try
        {
            points = curve.Tessellate().ToList();
        }
        catch (Exception)
        {
            points = new List<XYZ> { curve.GetEndPoint(0), curve.GetEndPoint(1) };
        }

        for (var index = 1; index < points.Count; index++)
        {
            var segment = Line.CreateBound(points[index - 1], points[index]);
            var normal = PlanNormalAt(segment, 0.5, outwardAtMid);
            var a = points[index - 1] + normal.Multiply(distance);
            var b = points[index] + normal.Multiply(distance);
            if (a.DistanceTo(b) * 304.8 < ExternalMinSegmentMm) continue;
            result.Add(Line.CreateBound(a, b));
        }

        return result;
    }

    /// <summary>Нормаль в плане в точке кривой, направленная в сторону эталонного направления наружу.</summary>
    private static XYZ PlanNormalAt(Curve curve, double parameter, XYZ referenceOutward)
    {
        XYZ? tangent;
        try
        {
            tangent = curve.ComputeDerivatives(parameter, true)?.BasisX;
        }
        catch (Exception)
        {
            tangent = null;
        }

        if (tangent is null) return referenceOutward;
        var plan = new XYZ(tangent.X, tangent.Y, 0);
        if (plan.GetLength() < 1e-9) return referenceOutward;
        plan = plan.Normalize();
        var normal = new XYZ(-plan.Y, plan.X, 0);
        return normal.DotProduct(referenceOutward) >= 0 ? normal : normal.Negate();
    }

    /// <summary>Переводит кривую в координаты проекта.</summary>
    private static Curve TransformCurve(Curve curve, Transform transform)
        => transform.IsIdentity ? curve.Clone() : curve.CreateTransformed(transform);

    /// <summary>
    ///     Добавляет ось контура с видом ребра (низ, верх, наклонное) и подписью витража. Нижняя ось
    ///     поднимается над низом витража, верхняя опускается под верх на отступ внутрь: соседние по
    ///     высоте витражи имеют общую грань, и без этого их отсечки встают друг в друга.
    /// </summary>
    private static void AddContourSegment(FacadeSourceSpec spec, Curve curve, double midZ)
    {
        double length;
        try
        {
            length = curve.Length;
        }
        catch (Exception)
        {
            return;
        }

        if (length * 304.8 < ExternalMinSegmentMm) return;
        var kind = ClassifyContourCurve(curve, midZ);
        var line = curve;
        if (spec.InsideOffsetFt > 0)
        {
            if (kind == ExternalKindBottom) line = TranslateZ(curve, spec.InsideOffsetFt);
            else if (kind == ExternalKindTop) line = TranslateZ(curve, -spec.InsideOffsetFt);
        }

        var segment = new Segment
        {
            SourceId = spec.Id,
            EnvelopeSourceId = spec.Id,
            WallId = spec.Id,
            Line = line,
            InwardA = PlanPerpendicular(line),
            InwardB = XYZ.BasisZ,
            Kind = kind
        };
        segment.CurtainLabels.Add(spec.Label);
        spec.Contour.Add(segment);
    }

    /// <summary>Сдвиг кривой по Z (смещение контура внутрь витража).</summary>
    private static Curve TranslateZ(Curve curve, double offset)
        => TransformCurve(curve, Transform.CreateTranslation(XYZ.BasisZ.Multiply(offset)));

    /// <summary>Вид ребра контура: низ/верх по положению относительно середины витража, торец или наклонное.</summary>
    private static string ClassifyContourCurve(Curve curve, double midZ)
    {
        var a = curve.GetEndPoint(0);
        var b = curve.GetEndPoint(1);
        var dz = Math.Abs(b.Z - a.Z) * 304.8;
        var dx = Math.Abs(b.X - a.X) * 304.8;
        var dy = Math.Abs(b.Y - a.Y) * 304.8;
        if (dz <= ExternalHorizontalToleranceMm)
            return (a.Z + b.Z) * 0.5 >= midZ ? ExternalKindTop : ExternalKindBottom;
        if (dx <= ExternalVerticalToleranceMm && dy <= ExternalVerticalToleranceMm) return ExternalKindVertical;
        return ExternalKindSloped;
    }

    /// <summary>Нормаль в плане, перпендикулярная оси: нужна для стабильной ориентации сечения при вставке.</summary>
    private static XYZ PlanPerpendicular(Curve curve)
    {
        XYZ? tangent;
        try
        {
            tangent = curve.ComputeDerivatives(0.5, true)?.BasisX;
        }
        catch (Exception)
        {
            tangent = null;
        }

        if (tangent is null) return XYZ.BasisX;
        var plan = new XYZ(tangent.X, tangent.Y, 0);
        if (plan.GetLength() < 1e-9) return XYZ.BasisX;
        plan = plan.Normalize();
        return new XYZ(-plan.Y, plan.X, 0);
    }

    /// <summary>Сравнение направлений в плане (без учёта Z).</summary>
    private static double PlanDot(XYZ left, XYZ right)
    {
        var a = new XYZ(left.X, left.Y, 0);
        var b = new XYZ(right.X, right.Y, 0);
        if (a.GetLength() < 1e-9 || b.GetLength() < 1e-9) return 0;
        return a.Normalize().DotProduct(b.Normalize());
    }

    /// <summary>Склеивает соседние коллинеарные оси внешнего контура в одну линию.</summary>
    /// <remarks>
    ///     Склейка выполняется цепочками: оси перебираются по возрастанию отметки, каждая цепь
    ///     хранит одну линию и растягивается по мере добавления соседей. Такой проход не
    ///     квадратичен по числу осей: на фасаде, смоделированном панелями, осей сотни, а не десятки.
    /// </remarks>
    private static void MergeExternalHorizontalSegments(FindResult result)
    {
        var mergeGap = 1000.0 / 304.8;
        var zTolerance = 60.0 / 304.8;
        var lineTolerance = 60.0 / 304.8;
        const double minDot = 0.9995;
        var horizontal = result.Segments.Where(x => x.Line is Line && IsExternalHorizontalKind(x.Kind)).ToList();
        if (horizontal.Count < 2) return;
        var chains = new List<Segment>();
        var merged = new List<Segment>();
        foreach (var segment in horizontal.OrderBy(x => x.Line.GetEndPoint(0).Z))
        {
            var line = (Line)segment.Line;
            var origin = line.GetEndPoint(0);
            var direction = line.Direction.Normalize();
            Segment? target = null;
            var bestGap = double.MaxValue;
            foreach (var chain in chains)
            {
                var chainLine = (Line)chain.Line;
                var chainOrigin = chainLine.GetEndPoint(0);
                var chainDirection = chainLine.Direction.Normalize();
                if (Math.Abs(chainOrigin.Z - origin.Z) > zTolerance) continue;
                if (Math.Abs(chainDirection.DotProduct(direction)) < minDot) continue;
                Func<XYZ, double> perpendicular = point => (point - chainOrigin).CrossProduct(chainDirection).GetLength();
                if (perpendicular(line.GetEndPoint(0)) > lineTolerance ||
                    perpendicular(line.GetEndPoint(1)) > lineTolerance) continue;
                var chainValues = new[] { 0.0, (chainLine.GetEndPoint(1) - chainOrigin).DotProduct(chainDirection) };
                var values = new[]
                {
                    (line.GetEndPoint(0) - chainOrigin).DotProduct(chainDirection),
                    (line.GetEndPoint(1) - chainOrigin).DotProduct(chainDirection)
                };
                var chainMin = chainValues.Min();
                var chainMax = chainValues.Max();
                var min = values.Min();
                var max = values.Max();
                var gap = min > chainMax ? min - chainMax : (chainMin > max ? chainMin - max : 0.0);
                if (gap > mergeGap || gap >= bestGap) continue;
                bestGap = gap;
                target = chain;
            }

            if (target is null)
            {
                chains.Add(segment);
                continue;
            }

            var targetLine = (Line)target.Line;
            var baseOrigin = targetLine.GetEndPoint(0);
            var baseDirection = targetLine.Direction.Normalize();
            var all = new[]
            {
                (targetLine.GetEndPoint(0) - baseOrigin).DotProduct(baseDirection),
                (targetLine.GetEndPoint(1) - baseOrigin).DotProduct(baseDirection),
                (line.GetEndPoint(0) - baseOrigin).DotProduct(baseDirection),
                (line.GetEndPoint(1) - baseOrigin).DotProduct(baseDirection)
            };
            var start = baseOrigin + baseDirection.Multiply(all.Min());
            var end = baseOrigin + baseDirection.Multiply(all.Max());
            if (start.DistanceTo(end) * 304.8 < ExternalMinSegmentMm) continue;
            target.Line = Line.CreateBound(start, end);
            foreach (var label in segment.CurtainLabels)
                if (!target.CurtainLabels.Contains(label)) target.CurtainLabels.Add(label);
            target.MergedSourceIds.Add(segment.EnvelopeSourceId);
            target.MergedSourceIds.AddRange(segment.MergedSourceIds);
            merged.Add(segment);
            result.Exclude("external_horizontal_fragments_merged");
        }

        if (merged.Count == 0) return;
        var remove = new HashSet<Segment>(merged);
        result.Segments.RemoveAll(remove.Contains);
    }

    /// <summary>Удаляет совпадающие оси контура (общий торец соседних витражей) и сводит их источники.</summary>
    private static void DeduplicateExternalSegments(FindResult result)
    {
        var byKey = new Dictionary<string, Segment>(StringComparer.Ordinal);
        var kept = new List<Segment>();
        foreach (var segment in result.Segments)
        {
            var key = Key(segment.Line);
            if (!byKey.TryGetValue(key, out var existing))
            {
                byKey[key] = segment;
                kept.Add(segment);
                continue;
            }

            foreach (var label in segment.CurtainLabels)
                if (!existing.CurtainLabels.Contains(label)) existing.CurtainLabels.Add(label);
            existing.MergedSourceIds.Add(segment.EnvelopeSourceId);
            existing.MergedSourceIds.AddRange(segment.MergedSourceIds);
            result.Exclude("external_contour_duplicates_removed");
        }

        result.Segments.Clear();
        result.Segments.AddRange(kept);
    }

    /// <summary>Горизонтальная ось контура: участвует в склейке и стыковке концов.</summary>
    private static bool IsExternalHorizontalKind(string kind)
        => kind is ExternalKindBottom or ExternalKindTop;

    /// <summary>
    ///     Регистр осей, уже выданных на предыдущих этажах: по одной прямой запоминается покрытый
    ///     интервал, потому что соседние этажи могут дать одну и ту же линию разной длины (13 стен
    ///     одного этажа и 10 стен другого). Так дубли убираются, но непокрытые куски линии остаются.
    /// </summary>
    internal sealed class ExternalLineRegistry
    {
        /// <summary>Покрытые интервалы по ключу прямой (проекция на направление, футы).</summary>
        public Dictionary<string, List<(double Start, double End)>> Coverage { get; } = new(StringComparer.Ordinal);

        /// <summary>Точные ключи геометрии для дуг и прочих кривых, у которых нет «прямой».</summary>
        public HashSet<string> ExactKeys { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>
    ///     Убирает оси, уже построенные на других этажах: витражи соседних этажей делят одну линию на
    ///     перекрытии, и без этого в модели оказываются два совпадающих элемента. Совпавшие участки
    ///     вычитаются из линии — если предыдущий этаж покрыл её лишь частично, остаток строится.
    /// </summary>
    /// <param name="result">Найденные оси этажа (изменяются на месте).</param>
    /// <param name="registry">Покрытие осей предыдущими этажами; пополняется осями этого этажа.</param>
    internal static void RemoveDuplicateContourSegments(FindResult result, ExternalLineRegistry registry)
    {
        if (result.Segments.Count == 0) return;
        var kept = new List<Segment>();
        var removed = 0;
        foreach (var segment in result.Segments)
        {
            if (segment.Line is Line line && IsExternalHorizontalKind(segment.Kind))
            {
                AddHorizontalWithoutCoveredParts(segment, line, registry, kept, ref removed);
                continue;
            }

            // Вертикальные торцы и кривые: точное совпадение геометрии.
            if (registry.ExactKeys.Add(Key(segment.Line))) kept.Add(segment);
            else removed++;
        }

        if (removed == 0) return;
        result.Excluded["external_duplicate_across_floors"] = removed;
        result.Segments.Clear();
        result.Segments.AddRange(kept);
    }

    /// <summary>Добавляет горизонтальную ось, вычитая участки, уже занятые осями предыдущих этажей.</summary>
    private static void AddHorizontalWithoutCoveredParts(Segment segment, Line line, ExternalLineRegistry registry,
        List<Segment> kept, ref int removed)
    {
        var key = LineIdentityKey(line);
        var direction = line.Direction.Normalize();
        var origin = line.GetEndPoint(0);
        var end = line.GetEndPoint(1);
        var a = (end - origin).DotProduct(direction);
        var start = 0.0;
        var finish = a;
        if (finish < start) (start, finish) = (finish, start);

        if (!registry.Coverage.TryGetValue(key, out var covered))
        {
            covered = new List<(double Start, double End)>();
            registry.Coverage[key] = covered;
        }

        var pieces = new List<(double Start, double End)>();
        if (covered.Count == 0)
        {
            pieces.Add((start, finish));
        }
        else
        {
            var cursor = start;
            foreach (var interval in covered.OrderBy(x => x.Start))
            {
                if (interval.End <= cursor || interval.Start >= finish) continue;
                if (interval.Start > cursor) pieces.Add((cursor, Math.Min(interval.Start, finish)));
                cursor = Math.Max(cursor, interval.End);
                if (cursor >= finish) break;
            }

            if (cursor < finish) pieces.Add((cursor, finish));
        }

        pieces = pieces.Where(piece => (piece.End - piece.Start) * 304.8 >= ExternalMinSegmentMm).ToList();
        if (pieces.Count == 0)
        {
            removed++;
            return;
        }

        foreach (var piece in pieces)
        {
            covered.Add(piece);
            if (Math.Abs(piece.Start - start) < 1e-9 && Math.Abs(piece.End - finish) < 1e-9)
            {
                kept.Add(segment);
                continue;
            }

            var copy = CloneSegment(segment, Line.CreateBound(origin + direction.Multiply(piece.Start),
                origin + direction.Multiply(piece.End)));
            kept.Add(copy);
        }
    }

    /// <summary>Копия оси с новой геометрией: источники, подписи витражей и вид сохраняются.</summary>
    private static Segment CloneSegment(Segment original, Curve line)
    {
        var copy = new Segment
        {
            SourceId = original.SourceId,
            EnvelopeSourceId = original.EnvelopeSourceId,
            EnvelopeElement = original.EnvelopeElement,
            WallId = original.WallId,
            Line = line,
            PlacementLine = original.PlacementLine,
            InwardA = original.InwardA,
            InwardB = original.InwardB,
            Kind = original.Kind,
            InteriorScores = original.InteriorScores,
            WallDistance = original.WallDistance
        };
        copy.MergedSourceIds.AddRange(original.MergedSourceIds);
        copy.CurtainLabels.AddRange(original.CurtainLabels);
        return copy;
    }

    /// <summary>
    ///     Ключ линии для сравнения между этажами: направление (со сменой знака), отметка и положение
    ///     прямой в плане. У дуг и прочих кривых — точный ключ геометрии.
    /// </summary>
    private static string LineIdentityKey(Curve curve)
    {
        if (curve is not Line line) return Key(curve);
        var direction = line.Direction;
        var dx = Math.Round(direction.X, 3);
        var dy = Math.Round(direction.Y, 3);
        var dz = Math.Round(direction.Z, 3);
        var flip = dx < 0
                   || (Math.Abs(dx) < 1e-9 && dy < 0)
                   || (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9 && dz < 0);
        if (flip)
        {
            dx = -dx;
            dy = -dy;
            dz = -dz;
        }

        var origin = line.GetEndPoint(0);
        var other = line.GetEndPoint(1);
        // Для любой точки прямой (origin + t·direction) × direction одинаков — это положение
        // прямой, а не выбранный конец.
        var perpendicular = origin.CrossProduct(new XYZ(dx, dy, dz)).GetLength();
        var minZ = Math.Min(origin.Z, other.Z);
        var maxZ = Math.Max(origin.Z, other.Z);
        return "L|" + dx + "," + dy + "," + dz
               + "|z=" + Math.Round(minZ * 304.8, 1) + ".." + Math.Round(maxZ * 304.8, 1)
               + "|p=" + Math.Round(perpendicular * 304.8, 1);
    }

    /// <summary>
    ///     Ищет оси внешней отсечки этажа: контуры витражей, дедупликация, склейка, стыковка углов и
    ///     вертикальные торцы по концам контура.
    /// </summary>
    private static FindResult FindExternalContours(ExternalFloor floor)
    {
        var result = new FindResult { FacadeFaces = floor.Sources.Count };
        foreach (var source in floor.Sources) result.Segments.AddRange(source.Contour);
        DeduplicateExternalSegments(result);
        MergeExternalHorizontalSegments(result);
        JoinExternalContourCorners(result);
        AddExternalContourVerticals(result);
        return result;
    }

    /// <summary>
    ///     Стыкует углы контура: каждая стена даёт свой смещённый наружу отрезок, и на повороте
    ///     фасада между концами соседних отрезков остаётся разрыв до двух отступов. Концы, оказавшиеся
    ///     рядом, сводятся в точку пересечения линий (для дуг и почти параллельных участков — в
    ///     середину зазора): контур замыкается и на криволинейном фасаде.
    /// </summary>
    private static void JoinExternalContourCorners(FindResult result)
    {
        var tolerance = 700.0 / 304.8;
        var arcTolerance = 200.0 / 304.8;
        var segments = result.Segments.Where(x => x.Line is not null && IsExternalHorizontalKind(x.Kind)).ToList();
        if (segments.Count < 2) return;
        var endpoints = new List<ContourEndpoint>();
        foreach (var segment in segments)
            for (var end = 0; end < 2; end++)
                endpoints.Add(new ContourEndpoint { Segment = segment, End = end, Point = segment.Line.GetEndPoint(end) });
        var updates = new Dictionary<Segment, XYZ?[]>();
        var joined = 0;
        for (var i = 0; i < endpoints.Count; i++)
        {
            var left = endpoints[i];
            if (left.Matched) continue;
            for (var j = i + 1; j < endpoints.Count; j++)
            {
                var right = endpoints[j];
                if (right.Matched || ReferenceEquals(left.Segment, right.Segment)) continue;
                var distance = left.Point.DistanceTo(right.Point);
                if (distance > tolerance) continue;
                var leftDirection = PlanDirection(left.Segment.Line);
                var rightDirection = PlanDirection(right.Segment.Line);
                if (leftDirection is null || rightDirection is null) continue;
                var dot = Math.Abs(leftDirection.DotProduct(rightDirection));
                var bothLines = left.Segment.Line is Line && right.Segment.Line is Line;
                if (bothLines && dot <= 0.999)
                {
                    var intersection = PlanLineIntersection(left.Point, leftDirection, right.Point, rightDirection);
                    if (intersection is not XYZ point) continue;
                    if (PlanDistance(point, left.Point) > tolerance * 1.5 ||
                        PlanDistance(point, right.Point) > tolerance * 1.5) continue;
                    UpdateEndpoint(updates, left.Segment, left.End, new XYZ(point.X, point.Y, left.Point.Z));
                    UpdateEndpoint(updates, right.Segment, right.End, new XYZ(point.X, point.Y, right.Point.Z));
                    left.Matched = true;
                    right.Matched = true;
                    joined++;
                    break;
                }

                // Дуги и почти параллельные участки: свести концы в середину зазора (зазор у стыка
                // витражей небольшой — иначе это не стык, а разрыв фасада).
                if (distance > arcTolerance) continue;
                if (bothLines && !IsSamePlanLine(left.Segment.Line, right.Point, 100.0 / 304.8)) continue;
                var middle = new XYZ((left.Point.X + right.Point.X) * 0.5,
                    (left.Point.Y + right.Point.Y) * 0.5, 0);
                UpdateEndpoint(updates, left.Segment, left.End, new XYZ(middle.X, middle.Y, left.Point.Z));
                UpdateEndpoint(updates, right.Segment, right.End, new XYZ(middle.X, middle.Y, right.Point.Z));
                left.Matched = true;
                right.Matched = true;
                joined++;
                break;
            }
        }

        if (joined == 0) return;
        foreach (var pair in updates)
        {
            var original = pair.Key.Line;
            var start = pair.Value[0] ?? original.GetEndPoint(0);
            var end = pair.Value[1] ?? original.GetEndPoint(1);
            if (start.DistanceTo(end) * 304.8 < ExternalMinSegmentMm) continue;
            var rebuilt = RebuildCurve(original, start, end);
            if (rebuilt is not null) pair.Key.Line = rebuilt;
        }
    }

    /// <summary>Перестраивает линию/дугу с новыми концами; прочие кривые не трогаются.</summary>
    private static Curve? RebuildCurve(Curve original, XYZ start, XYZ end)
    {
        if (original is Line) return Line.CreateBound(start, end);
        if (original is not Arc) return null;
        try
        {
            return Arc.Create(start, end, original.Evaluate(0.5, true));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Добавляет вертикальные торцы только на **свободных концах** контура: торец ставится там,
    ///     где нижняя и верхняя линии контура заканчиваются, не встречая другого витража. На стыке
    ///     (угле) двух витражей обе линии сходятся в одну точку — торец «между витражами» не нужен,
    ///     и такой случай пропускается (признак — более одного конца в одной точке плана).
    /// </summary>
    private static void AddExternalContourVerticals(FindResult result)
    {
        var tolerance = 50.0 / 304.8;
        var bottoms = new List<ContourEndpoint>();
        var tops = new List<ContourEndpoint>();
        foreach (var segment in result.Segments)
        {
            if (segment.Line is null) continue;
            if (segment.Kind == ExternalKindBottom)
                for (var end = 0; end < 2; end++)
                    bottoms.Add(new ContourEndpoint { Segment = segment, End = end, Point = segment.Line.GetEndPoint(end) });
            else if (segment.Kind == ExternalKindTop)
                for (var end = 0; end < 2; end++)
                    tops.Add(new ContourEndpoint { Segment = segment, End = end, Point = segment.Line.GetEndPoint(end) });
        }

        if (bottoms.Count == 0 || tops.Count == 0) return;

        var bottomByPlan = GroupByPlan(bottoms);
        var topByPlan = GroupByPlan(tops);
        foreach (var pair in bottomByPlan)
        {
            // Свободный конец: в этой точке плана ровно один конец нижней и ровно один конец верхней
            // линии. Если концов два (угол, где встретились два витража), вертикальный торец не нужен.
            if (pair.Value.Count != 1) continue;
            if (!topByPlan.TryGetValue(pair.Key, out var topGroup) || topGroup.Count != 1) continue;
            var bottom = pair.Value[0];
            var top = topGroup[0];
            if (PlanDistance(bottom.Point, top.Point) > tolerance) continue;
            if (Math.Abs(top.Point.Z - bottom.Point.Z) * 304.8 < ExternalMinSegmentMm) continue;
            var vertical = new Segment
            {
                SourceId = bottom.Segment.EnvelopeSourceId,
                EnvelopeSourceId = bottom.Segment.EnvelopeSourceId,
                WallId = bottom.Segment.WallId,
                Line = Line.CreateBound(bottom.Point, top.Point),
                InwardA = XYZ.BasisX,
                InwardB = XYZ.BasisZ,
                Kind = ExternalKindVertical
            };
            foreach (var label in bottom.Segment.CurtainLabels)
                if (!vertical.CurtainLabels.Contains(label)) vertical.CurtainLabels.Add(label);
            foreach (var label in top.Segment.CurtainLabels)
                if (!vertical.CurtainLabels.Contains(label)) vertical.CurtainLabels.Add(label);
            vertical.MergedSourceIds.AddRange(bottom.Segment.MergedSourceIds);
            vertical.MergedSourceIds.AddRange(top.Segment.MergedSourceIds);
            result.Segments.Add(vertical);
        }
    }

    /// <summary>Группирует концы контура по точке плана (после стыковки углов точки совпадают).</summary>
    private static Dictionary<string, List<ContourEndpoint>> GroupByPlan(List<ContourEndpoint> endpoints)
    {
        var groups = new Dictionary<string, List<ContourEndpoint>>(StringComparer.Ordinal);
        foreach (var endpoint in endpoints)
        {
            var key = PlanKey(endpoint.Point);
            if (!groups.TryGetValue(key, out var list))
            {
                list = new List<ContourEndpoint>();
                groups[key] = list;
            }

            list.Add(endpoint);
        }

        return groups;
    }

    /// <summary>Ключ точки в плане для группировки совпадающих углов (округление до 10 мм).</summary>
    private static string PlanKey(XYZ point)
        => Math.Round(point.X * 304.8 / 10.0) + "," + Math.Round(point.Y * 304.8 / 10.0);

    /// <summary>Конец оси контура этажа: для стыковки углов и поиска пар нижний/верхний контур.</summary>
    private sealed class ContourEndpoint
    {
        public Segment Segment = null!;
        public int End;
        public XYZ Point = null!;
        public bool Matched;
    }

    /// <summary>Запоминает новое положение конца оси (0 — начало, 1 — конец).</summary>
    private static void UpdateEndpoint(Dictionary<Segment, XYZ?[]> updates, Segment segment, int end, XYZ point)
    {
        if (!updates.TryGetValue(segment, out var points))
        {
            points = new XYZ?[2];
            updates[segment] = points;
        }

        points[end] = point;
    }

    /// <summary>Направление оси в плане; null — ось вертикальная и в плане вырождена.</summary>
    private static XYZ? PlanDirection(Curve curve)
    {
        XYZ? tangent;
        try
        {
            tangent = curve.ComputeDerivatives(0.5, true)?.BasisX;
        }
        catch (Exception)
        {
            tangent = null;
        }

        if (tangent is null) return null;
        var plan = new XYZ(tangent.X, tangent.Y, 0);
        return plan.GetLength() < 1e-9 ? null : plan.Normalize();
    }

    /// <summary>Точка пересечения двух прямых в плане (через их точки и единичные направления).</summary>
    private static XYZ? PlanLineIntersection(XYZ pointA, XYZ directionA, XYZ pointB, XYZ directionB)
    {
        var cross = directionA.X * directionB.Y - directionA.Y * directionB.X;
        if (Math.Abs(cross) < 1e-6) return null;
        var deltaX = pointB.X - pointA.X;
        var deltaY = pointB.Y - pointA.Y;
        var t = (deltaX * directionB.Y - deltaY * directionB.X) / cross;
        return new XYZ(pointA.X + directionA.X * t, pointA.Y + directionA.Y * t, 0);
    }

    /// <summary>Расстояние между точками в плане.</summary>
    private static double PlanDistance(XYZ left, XYZ right)
        => Math.Sqrt((left.X - right.X) * (left.X - right.X) + (left.Y - right.Y) * (left.Y - right.Y));

    /// <summary>Лежит ли точка практически на прямой в плане, в пределах допуска.</summary>
    private static bool IsSamePlanLine(Curve line, XYZ point, double tolerance)
    {
        var direction = PlanDirection(line);
        if (direction is null) return false;
        var origin = line.GetEndPoint(0);
        var perpendicular = (point.X - origin.X) * direction.Y - (point.Y - origin.Y) * direction.X;
        return Math.Abs(perpendicular) <= tolerance;
    }

    /// <summary>Коды фасада из строки через «;»/«,»; пусто — код по умолчанию.</summary>
    private static HashSet<string> SplitFacadeCodes(string facadeCode)
    {
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(facadeCode))
        {
            foreach (var code in facadeCode.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = code.Trim();
                if (trimmed.Length > 0) codes.Add(trimmed);
            }
        }

        if (codes.Count == 0) codes.Add(CutoffDefaults.FacadeCode);
        return codes;
    }

    /// <summary>
    ///     Подходит ли код классификатора под настройку «Код фасада»: проверка по **вхождению** без
    ///     учёта регистра — при коде «11.01.01» подойдут и «11.01.01», и «11.01.01.01».
    /// </summary>
    private static bool MatchesFacadeCode(string? elementCode, HashSet<string> codes)
    {
        var actual = (elementCode ?? string.Empty).Trim();
        if (actual.Length == 0) return false;
        foreach (var code in codes)
        {
            if (actual.IndexOf(code, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }

        return false;
    }

    /// <summary>Собирает витражи и их контуры; счётчики нужны для сообщений операции.</summary>
    private sealed class FacadeContourCollection
    {
        public List<FacadeSourceSpec> Sources { get; } = new();
        public int WithoutContour;
        public int OutwardUnknown;
        public int ExcludedByComment;
        public int ExcludedParts;
        public int WithoutGeometry;
        public int FaceMode;
        public int AxisMode;
    }

    /// <summary>Грань витража-кандидат: её контур и нормаль в координатах проекта.</summary>
    private sealed class FacadeFaceCandidate
    {
        public Face Face = null!;
        public List<Curve> Outline = new();
        public XYZ Representative = null!;
        public XYZ Normal = null!;
        public double Area;
        public bool RoomOnNormalSide;
        public bool RoomOnOppositeSide;
        public bool OutwardKnown;
    }

    /// <summary>Подпись для комментария отсечки: в имени связи не должно быть разделителей маркера.</summary>
    private static string SanitizeCommentPart(string text)
        => text.Replace("|", "/").Replace(";", ",");
}
