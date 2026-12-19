using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Контуры элементов в плане для геометрических методов ТЭП: у стен — полоса по оси
///     (<c>LocationCurve</c>), у панелей витража — проекция панели на план, у перекрытий, крыш и
///     фундаментных плит — внешняя горизонтальная грань геометрии (запасной контур для этажей, где
///     стены не смоделированы, и контур подземной части до фундаментной плиты включительно).
/// </summary>
/// <remarks>
///     Контур — необязательная часть записи снимка: ошибка чтения одного элемента даёт
///     <see langword="null" /> и не убирает элемент из снимка. Стены читаются по кривой оси, без
///     солидной геометрии: их десятки тысяч, и геометрия каждой стоила бы секунд;
///     перекрытия и крыши читаются по геометрии, их сотни. Панели витража читаются по геометрии в
///     Coarse-качестве (фасад — в основном панели, тысячи элементов), поэтому Revit-слой
///     вызывает <see cref="ReadPanelFootprint" /> только для панелей, прошедших фильтр кодов фасада.
///     Точки контура — метры в координатах активного документа (как и отметки снимка), последняя
///     точка не повторяет первую: полигон замкнут неявно. Порядок точек и направление обхода Core
///     нормализует сам.
/// </remarks>
internal static class TepFootprintReader
{
    /// <summary>Толщина контура витража и стены без собственной толщины, м.</summary>
    private const double DefaultWallWidthMeters = 0.05;

    /// <summary>Минимальная толщина контура стены, м: тоньше контур вырождается в линию.</summary>
    private const double MinWallWidthMeters = 0.02;

    /// <summary>Горизонтальной считается грань с |FaceNormal.Z| не меньше этого значения.</summary>
    private const double HorizontalNormalThreshold = 0.95;

    /// <summary>Точки ближе этого расстояния (в метрах) считаются совпадающими.</summary>
    private const double PointToleranceMeters = 1e-6;

    /// <summary>Предел удлинения митра: почти развёрнутая ось стены дала бы «шип» вместо угла.</summary>
    private const double MiterLimit = 4;

    /// <summary>Минимальная площадь проекции панели витража в плане, м²: меньше — вырожденный контур.</summary>
    private const double MinPanelAreaSquareMeters = 1e-4;

    /// <summary>Допуск коллинеарности при построении выпуклой оболочки, м² (векторное произведение).</summary>
    private const double HullCrossTolerance = 1e-6;

    /// <summary>Предел глубины обхода вложенной геометрии панели — защита от зацикливания ссылок.</summary>
    private const int MaxGeometryDepth = 8;

    /// <summary>
    ///     Точка документа в координатах активного документа: цепочка преобразований хранится от
    ///     активного документа к вложенному, поэтому применяется с конца — точка дочернего документа
    ///     переводится в координаты родителя, затем в … и наконец в координаты активного документа.
    /// </summary>
    /// <param name="point">Точка в координатах документа.</param>
    /// <param name="toActive">Цепочка преобразований документа в активный документ.</param>
    /// <returns>Точка в координатах активного документа.</returns>
    public static XYZ ApplyToActive(XYZ point, IReadOnlyList<Transform> toActive)
    {
        for (var index = toActive.Count - 1; index >= 0; index--) point = toActive[index].OfPoint(point);

        return point;
    }

    /// <summary>
    ///     Контур стены в плане: ось из <c>LocationCurve</c> расширяется на половину
    ///     толщины в обе стороны, концы оси продлеваются на половину толщины наружу (иначе полосы
    ///     смежных стен сходятся в точке и во внешнем контуре остаются щели). На внутренних вершинах
    ///     оси строится митр — пересечение смещённых сегментов.
    /// </summary>
    /// <param name="wall">Стена, в том числе витраж.</param>
    /// <param name="toActive">Цепочка преобразований документа в активный документ.</param>
    /// <returns>Замкнутый контур в метрах или <see langword="null" />, если ось не прочиталась или выродилась.</returns>
    public static IReadOnlyList<TepPoint2>? ReadWallFootprint(Wall wall, IReadOnlyList<Transform> toActive)
    {
        try
        {
            // Ось стены — LocationCurve; у in-place стен и витражных систем её нет, контур им не строится.
            if (wall.Location is not LocationCurve location) return null;

            Curve? curve = location.Curve;
            if (curve is null) return null;

            // Кривая любого вида разворачивается в полилинию: прямая даёт два конца, дуга — несколько
            // сегментов; отдельно разбирать Line и Arc не нужно.
            IList<XYZ> tessellated = curve.Tessellate();
            if (tessellated is null) return null;

            var axis = new List<TepPoint2>(tessellated.Count);
            AppendPlanarPoints(tessellated, axis, toActive);

            // Замкнутая ось (полный круг) полосы не даёт: у стены ось — отрезок или дуга.
            if (axis.Count > 1 && IsSamePoint(axis[0], axis[axis.Count - 1])) return null;
            if (axis.Count < 2) return null;

            List<TepPoint2>? polygon = BuildWallPolygon(axis, ReadWallWidthMeters(wall) / 2);
            return polygon is not null && IsFinite(polygon) ? polygon : null;
        }
        catch (Exception)
        {
            // Контур необязателен: без него элемент остаётся в снимке с отметками и параметрами.
            return null;
        }
    }

    /// <summary>
    ///     Контур панели витража в плане: проекция геометрии панели на плоскость XY (выпуклая оболочка
    ///     рёбер её солидов).
    /// </summary>
    /// <remarks>
    ///     Вертикальная панель в плане — тонкая полоса (толщина × ширина), поэтому проекция нужна, когда
    ///     витраж смоделирован панелями/системой витража без стены-основания: стены у такой конструкции
    ///     может не быть вовсе. У панелей наклонных/горизонтальных участков фасада проекция в плане шире
    ///     толщины панели — это осознанно: контур фасада берётся по фактическому положению панелей.
    ///     Геометрия читается в Coarse-качестве: панелей в модели тысячи, и это самая дорогая часть
    ///     снимка — Revit-слой вызывает метод только для панелей, прошедших фильтр кодов фасада.
    /// </remarks>
    /// <param name="element">Панель витража (элемент категории «Панели витража»).</param>
    /// <param name="toActive">Цепочка преобразований документа в активный документ.</param>
    /// <returns>Замкнутый контур в метрах или <see langword="null" />, если геометрии/проекции нет.</returns>
    public static IReadOnlyList<TepPoint2>? ReadPanelFootprint(Element element, IReadOnlyList<Transform> toActive)
    {
        try
        {
            var options = new Options
            {
                DetailLevel = ViewDetailLevel.Coarse,
                ComputeReferences = false
            };

            GeometryElement? geometry = element.get_Geometry(options);
            if (geometry is null) return null;

            var points = new List<XYZ>();
            CollectSolidEdgePoints(geometry, points, depth: 0);
            if (points.Count < 3) return null;

            var planar = new List<TepPoint2>(points.Count);
            AppendPlanarPoints(points, planar, toActive);

            List<TepPoint2>? hull = BuildConvexHull(planar);
            if (hull is null || hull.Count < 3) return null;
            if (Math.Abs(SignedArea(hull)) <= MinPanelAreaSquareMeters) return null;

            // Одинаковый положительный обход, как у контуров стен и плит: Core нормализует порядок сам.
            if (SignedArea(hull) < 0) hull.Reverse();

            return IsFinite(hull) ? hull : null;
        }
        catch (Exception)
        {
            // Контур необязателен: без него панель остаётся в снимке с отметками и параметрами.
            return null;
        }
    }

    /// <summary>
    ///     Точки рёбер всех солидов геометрии: у панели витража обычно один тонкий солид, но система
    ///     витража может отдать вложенную геометрию (<see cref="GeometryInstance" />) — обходим рекурсивно.
    /// </summary>
    private static void CollectSolidEdgePoints(GeometryObject geometry, List<XYZ> points, int depth)
    {
        if (depth > MaxGeometryDepth) return;

        switch (geometry)
        {
            case GeometryElement group:
                {
                    // Корень element.get_Geometry и геометрия вложенного экземпляра — группы: обходим детей.
                    foreach (GeometryObject child in group) CollectSolidEdgePoints(child, points, depth + 1);
                    return;
                }

            case Solid solid:
                {
                    EdgeArray edges;
                    try
                    {
                        edges = solid.Edges;
                    }
                    catch (Exception)
                    {
                        return;
                    }

                    for (var index = 0; index < edges.Size; index++)
                    {
                        IList<XYZ> tessellated;
                        try
                        {
                            tessellated = edges.get_Item(index).Tessellate();
                        }
                        catch (Exception)
                        {
                            continue;
                        }

                        if (tessellated is null) continue;
                        foreach (XYZ point in tessellated) points.Add(point);
                    }

                    return;
                }

            case GeometryInstance instance:
                {
                    GeometryElement? instanceGeometry = instance.GetInstanceGeometry();
                    if (instanceGeometry is null) return;

                    foreach (GeometryObject child in instanceGeometry) CollectSolidEdgePoints(child, points, depth + 1);
                    return;
                }
        }
    }

    /// <summary>
    ///     Выпуклая оболочка точек в плане (монотонная цепь Эндрю): панель витража в плане — тонкая
    ///     полоса, её рёбра дают десятки близких точек; оболочка оставляет углы полосы и выбрасывает
    ///     дубли и коллинеарные вершины.
    /// </summary>
    /// <returns>Вершины оболочки без повтора первой точки или <see langword="null" /> при вырождении.</returns>
    private static List<TepPoint2>? BuildConvexHull(List<TepPoint2> source)
    {
        var finite = new List<TepPoint2>(source.Count);
        foreach (TepPoint2 point in source)
        {
            if (!IsFinite(point.X) || !IsFinite(point.Y)) continue;
            finite.Add(point);
        }

        if (finite.Count < 3) return null;

        finite.Sort((first, second) =>
        {
            int byX = first.X.CompareTo(second.X);
            return byX != 0 ? byX : first.Y.CompareTo(second.Y);
        });

        var unique = new List<TepPoint2>(finite.Count);
        foreach (TepPoint2 point in finite)
        {
            if (unique.Count > 0 && IsSamePoint(unique[unique.Count - 1], point)) continue;
            unique.Add(point);
        }

        if (unique.Count < 3) return null;

        var hull = new List<TepPoint2>(unique.Count * 2);
        foreach (TepPoint2 point in unique)
        {
            while (hull.Count >= 2
                   && Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= HullCrossTolerance)
            {
                hull.RemoveAt(hull.Count - 1);
            }

            hull.Add(point);
        }

        int lowerCount = hull.Count + 1;
        for (var index = unique.Count - 2; index >= 0; index--)
        {
            TepPoint2 point = unique[index];
            while (hull.Count >= lowerCount
                   && Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= HullCrossTolerance)
            {
                hull.RemoveAt(hull.Count - 1);
            }

            hull.Add(point);
        }

        // Последняя точка оболочки повторяет первую — снимок хранит полигон без дубля замыкания.
        hull.RemoveAt(hull.Count - 1);
        return hull;
    }

    /// <summary>Векторное произведение (second − first) × (third − first): положительное — левый поворот.</summary>
    private static double Cross(TepPoint2 first, TepPoint2 second, TepPoint2 third) =>
        (second.X - first.X) * (third.Y - first.Y) - (second.Y - first.Y) * (third.X - first.X);

    /// <summary>
    ///     Контур перекрытия, крыши или фундаментной плиты в плане: внешний контур (без отверстий) самой
    ///     большой горизонтальной грани самого объёмного солида. Используется Core как запасной контур
    ///     для этажей без смоделированных стен и как контур фундаментной плиты подземной части.
    /// </summary>
    /// <param name="element">Перекрытие, крыша или фундаментная плита.</param>
    /// <param name="toActive">Цепочка преобразований документа в активный документ.</param>
    /// <returns>Замкнутый контур в метрах или <see langword="null" />, если горизонтальной грани нет.</returns>
    public static IReadOnlyList<TepPoint2>? ReadHorizontalFootprint(Element element, IReadOnlyList<Transform> toActive)
    {
        try
        {
            // Геометрия читается один раз на элемент; перекрытий и крыш в модели сотни, а не десятки тысяч.
            var options = new Options
            {
                DetailLevel = ViewDetailLevel.Fine,
                ComputeReferences = false
            };

            GeometryElement? geometry = element.get_Geometry(options);
            if (geometry is null) return null;

            Solid? solid = FindLargestSolid(geometry);
            if (solid is null) return null;

            // Наклонная кровля без горизонтальной грани контура-фолбэка не даёт — элемент не теряется.
            Face? face = FindLargestHorizontalFace(solid);
            if (face is null) return null;

            IList<CurveLoop> loops = face.GetEdgesAsCurveLoops();
            return loops is null || loops.Count == 0 ? null : ReadLargestCurveLoop(loops, toActive);
        }
        catch (Exception)
        {
            // Геометрия необязательна: без неё элемент остаётся в снимке с площадью и объёмом.
            return null;
        }
    }

    /// <summary>
    ///     Самый объёмный солид геометрии элемента: у перекрытия/крыши это тело плиты, остальные
    ///     солиды (вставки, мелкие детали) контур не определяют.
    /// </summary>
    private static Solid? FindLargestSolid(GeometryElement geometry)
    {
        Solid? largest = null;
        var largestVolume = 0.0;

        foreach (GeometryObject geometryObject in geometry)
        {
            if (geometryObject is not Solid solid) continue;

            double volume;
            try
            {
                volume = solid.Volume;
            }
            catch (Exception)
            {
                // Пустой или невалидный солид объёма не имеет — не кандидат.
                continue;
            }

            if (volume <= largestVolume) continue;
            largestVolume = volume;
            largest = solid;
        }

        return largest;
    }

    /// <summary>
    ///     Самая большая по площади горизонтальная плоская грань солида: у плиты это верхняя или
    ///     нижняя грань, у наклонной кровли горизонтальной грани может не быть вовсе.
    /// </summary>
    private static Face? FindLargestHorizontalFace(Solid solid)
    {
        Face? largest = null;
        var largestArea = 0.0;

        foreach (Face face in solid.Faces)
        {
            if (face is not PlanarFace planar) continue;
            if (Math.Abs(planar.FaceNormal.Z) < HorizontalNormalThreshold) continue;

            double area;
            try
            {
                area = Math.Abs(planar.Area);
            }
            catch (Exception)
            {
                continue;
            }

            if (area <= largestArea) continue;
            largestArea = area;
            largest = planar;
        }

        return largest;
    }

    /// <summary>
    ///     Внешний контур грани: из петель рёбер берётся петля с наибольшей абсолютной площадью,
    ///     внутренние петли (отверстия) отбрасываются — Core ждёт один внешний контур.
    /// </summary>
    private static IReadOnlyList<TepPoint2>? ReadLargestCurveLoop(
        IList<CurveLoop> loops,
        IReadOnlyList<Transform> toActive)
    {
        List<TepPoint2>? outer = null;
        var outerArea = 0.0;

        foreach (CurveLoop loop in loops)
        {
            List<TepPoint2>? points = ReadCurveLoop(loop, toActive);
            if (points is null) continue;

            double area = Math.Abs(SignedArea(points));
            if (area <= outerArea) continue;

            outerArea = area;
            outer = points;
        }

        if (outer is null) return null;

        // Одинаковый положительный обход у стен и плит: Core нормализует контуры сам, но
        // единообразие ему не мешает.
        if (SignedArea(outer) < 0) outer.Reverse();

        return IsFinite(outer) ? outer : null;
    }

    /// <summary>
    ///     Точки петли рёбер: каждая кривая разворачивается в полилинию (дуги дают несколько точек),
    ///     совпадающие концы соседних кривых склеиваются, замкнутая петля теряет повтор первой точки.
    /// </summary>
    private static List<TepPoint2>? ReadCurveLoop(CurveLoop loop, IReadOnlyList<Transform> toActive)
    {
        var points = new List<TepPoint2>();

        foreach (Curve curve in loop)
        {
            IList<XYZ> tessellated = curve.Tessellate();
            if (tessellated is null) continue;

            AppendPlanarPoints(tessellated, points, toActive);
        }

        // Петля замкнута: последняя точка повторяет первую, а снимок хранит полигон без дубля.
        if (points.Count > 1 && IsSamePoint(points[0], points[points.Count - 1])) points.RemoveAt(points.Count - 1);

        return points.Count >= 3 ? points : null;
    }

    /// <summary>
    ///     Строит полосу вокруг оси стены: одна сторона оси со смещением +width/2, затем другая со
    ///     смещением −width/2 в обратном порядке. Концы оси продлеваются на width/2 наружу, поэтому
    ///     смежные стены перекрываются на углах. Внутренние вершины получают митр — пересечение
    ///     смещённых сегментов, что сохраняет толщину стены на повороте.
    /// </summary>
    /// <param name="axis">Ось стены в метрах: не меньше двух различных точек, без замыкания.</param>
    /// <param name="halfWidthMeters">Половина толщины контура, м; положительная.</param>
    /// <returns>Замкнутый полигон без повтора последней точки или <see langword="null" /> при вырождении.</returns>
    private static List<TepPoint2>? BuildWallPolygon(List<TepPoint2> axis, double halfWidthMeters)
    {
        var segments = axis.Count - 1;
        var normals = new TepPoint2[segments];

        for (var index = 0; index < segments; index++)
        {
            double dx = axis[index + 1].X - axis[index].X;
            double dy = axis[index + 1].Y - axis[index].Y;
            double length = Math.Sqrt(dx * dx + dy * dy);
            if (length < PointToleranceMeters) return null;

            // Правая нормаль к сегменту в плоскости XY: d = (dx, dy) → n = (dy, -dx) / |d|.
            normals[index] = new TepPoint2(dy / length, -dx / length);
        }

        var vertexNormals = new TepPoint2[axis.Count];
        for (var index = 0; index < axis.Count; index++)
        {
            if (index == 0 || index == axis.Count - 1)
            {
                vertexNormals[index] = normals[index == 0 ? 0 : segments - 1];
                continue;
            }

            TepPoint2 previous = normals[index - 1];
            TepPoint2 next = normals[index];
            double sumX = previous.X + next.X;
            double sumY = previous.Y + next.Y;
            double sumLength = Math.Sqrt(sumX * sumX + sumY * sumY);
            if (sumLength < PointToleranceMeters) return null;

            double miterX = sumX / sumLength;
            double miterY = sumY / sumLength;

            // Косинус половины угла поворота: митр удлиняется в 1/cos раз, и на почти развёрнутой
            // оси (шип вместо угла) контур не строится.
            double cosine = miterX * previous.X + miterY * previous.Y;
            if (cosine < 1 / MiterLimit) return null;

            vertexNormals[index] = new TepPoint2(miterX / cosine, miterY / cosine);
        }

        var polygon = new List<TepPoint2>(axis.Count * 2);

        for (var index = 0; index < axis.Count; index++)
        {
            double extension = index == 0 ? -halfWidthMeters : index == axis.Count - 1 ? halfWidthMeters : 0;
            polygon.Add(OffsetPoint(axis[index], vertexNormals[index], halfWidthMeters, extension));
        }

        for (var index = axis.Count - 1; index >= 0; index--)
        {
            double extension = index == 0 ? -halfWidthMeters : index == axis.Count - 1 ? halfWidthMeters : 0;
            polygon.Add(OffsetPoint(axis[index], vertexNormals[index], -halfWidthMeters, extension));
        }

        return polygon;
    }

    /// <summary>
    ///     Смещает точку оси на <paramref name="lateralMeters" /> по нормали и на
    ///     <paramref name="alongMeters" /> вдоль оси (направление оси — <c>(-n.Y, n.X)</c>).
    /// </summary>
    private static TepPoint2 OffsetPoint(TepPoint2 point, TepPoint2 normal, double lateralMeters, double alongMeters) =>
        new(point.X + normal.X * lateralMeters - normal.Y * alongMeters,
            point.Y + normal.Y * lateralMeters + normal.X * alongMeters);

    /// <summary>
    ///     Толщина контура стены в метрах. Curtain wall собственной толщины не имеет (или её не
    ///     прочитать) — контуру нужна тонкая полоса; слишком тонкая стена тоже даёт вырожденный
    ///     контур, поэтому толщина не меньше <see cref="MinWallWidthMeters" />.
    /// </summary>
    private static double ReadWallWidthMeters(Wall wall)
    {
        double widthFeet;
        try
        {
            widthFeet = wall.Width;
        }
        catch (Exception)
        {
            widthFeet = 0;
        }

        if (widthFeet <= 0) widthFeet = DefaultWallWidthMeters.FromMeters();

        return Math.Max(TepUnits.ToMeters(widthFeet), MinWallWidthMeters);
    }

    /// <summary>
    ///     Добавляет точки кривой в полигон: точка переводится в координаты активного документа,
    ///     теряет Z и пересчитывается в метры; совпадающие соседние точки склеиваются.
    /// </summary>
    private static void AppendPlanarPoints(
        IEnumerable<XYZ> source,
        List<TepPoint2> target,
        IReadOnlyList<Transform> toActive)
    {
        foreach (XYZ point in source)
        {
            XYZ active = ApplyToActive(point, toActive);
            var planar = new TepPoint2(TepUnits.ToMeters(active.X), TepUnits.ToMeters(active.Y));
            if (target.Count > 0 && IsSamePoint(target[target.Count - 1], planar)) continue;

            target.Add(planar);
        }
    }

    /// <summary>Две точки — одна и та же вершина полигона (в пределах <see cref="PointToleranceMeters" />).</summary>
    private static bool IsSamePoint(TepPoint2 first, TepPoint2 second)
    {
        double dx = first.X - second.X;
        double dy = first.Y - second.Y;

        return dx * dx + dy * dy <= PointToleranceMeters * PointToleranceMeters;
    }

    /// <summary>Площадь полигона со знаком (формула шнурков): знак задаёт направление обхода.</summary>
    private static double SignedArea(IReadOnlyList<TepPoint2> points)
    {
        var twiceArea = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            TepPoint2 current = points[index];
            TepPoint2 next = points[(index + 1) % points.Count];
            twiceArea += current.X * next.Y - next.X * current.Y;
        }

        return twiceArea / 2;
    }

    /// <summary>Все координаты конечны: NaN и бесконечность в снимок попасть не должны.</summary>
    private static bool IsFinite(IReadOnlyList<TepPoint2> points)
    {
        foreach (TepPoint2 point in points)
        {
            if (!IsFinite(point.X) || !IsFinite(point.Y)) return false;
        }

        return true;
    }

    /// <summary>Значение конечно (не NaN и не бесконечность).</summary>
    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
