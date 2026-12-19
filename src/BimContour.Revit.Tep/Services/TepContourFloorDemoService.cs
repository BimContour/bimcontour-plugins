using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Tep.Core.Text;
using BimContour.Revit.Ui;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Создание проверочных площадей по вычисленным контурам этажей и их удаление. Нужны, чтобы
///     проверяющий увидел в модели ровно ту площадь/периметр/объём, которые плагин взял в расчёт по
///     выбранному корпусу. Каждая площадь приходит со своим кодом позиции
///     (<see cref="TepCheckFloorArea" />): по коду создаётся/выбирается тип «ТЭП 777.NN», на элемент
///     пишется расчётная величина позиции — площадь контура, площадь × высота этажа или периметр ×
///     высота этажа. Исходные элементы контура (плиты и стены) выделяет менеджер: контур хранит их
///     состав (<see cref="TepFloorContour.SourceElements" />).
/// </summary>
/// <remarks>
///     Работает на Revit-потоке, в собственной транзакции. Созданные площади помечаются
///     <see cref="TepContourDemo.PlateCommentsMarker" /> в «Комментариях», поэтому повторный показ
///     заменяет предыдущие проверочные площади, а кнопка «Удалить проверенные элементы» удаляет только их.
///     Core присылает уже очищенный контур (<see cref="TepContourUnion.CleanOuterContour" />: без повторов
///     и вершин на прямых; самопересечения разрешены повторным объединением Clipper2, самокасание в
///     вершине — разбиением на простые петли <see cref="TepContourUnion.SplitRepeatedVertices" />). Revit всё равно
///     иногда отклоняет корректный с виду контур («cannot compose a valid boundary») — тогда площадь
///     строится по тому же контуру с обратным обходом или после чистки, а если не помогло, контур
///     пропускается и его точки пишутся в лог плагина. Уровень активного документа выбирает
///     <see cref="TepActiveLevelResolver" />: точное совпадение номера этажа, затем — по отметке контура
///     (<see cref="TepFloorContour.ElevationMeters" />) ближайший уровень со смещением площади.
///     У контуров ГНС отметка не записывается, поэтому для них работает только точное совпадение
///     номера уровня — как и раньше.
/// </remarks>
public sealed class TepContourFloorDemoService
{
    private const double FeetPerMeter = 1.0 / 0.3048;
    private const double PointToleranceMeters = 0.001;

    /// <summary>
    ///     Создаёт проверочные площади по контурам позиций (в активном документе) и удаляет предыдущие
    ///     проверочные площади.
    /// </summary>
    /// <param name="document">Документ, в котором создаются проверочные площади (активный документ).</param>
    /// <param name="areas">
    ///     Проверочные площади отчёта: контур этажа, код позиции и расчётная величина, записываемая
    ///     на элемент. У разных позиций может быть один и тот же контур — у каждой свой код и элемент.
    /// </param>
    /// <param name="settings">Настройки расчёта: имя параметра этажа у уровней и параметры служебных значений.</param>
    /// <param name="corpus">Корпус расчёта — попадает в «Марку» площади; может быть <see langword="null" />.</param>
    public TepContourDemoResult Create(
        Document document,
        IReadOnlyList<TepCheckFloorArea> areas,
        TepSettings settings,
        string? corpus = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (areas is null || areas.Count == 0)
            return new TepContourDemoResult(error: "Нет контуров для показа: сначала выполните расчёт и выберите геометрическую позицию.");

        if (document.IsReadOnly)
            return new TepContourDemoResult(error: "Активный документ открыт только для чтения — создавать проверочные площади нельзя.");

        // Уровень активного документа: точное совпадение номера этажа, а если его нет — по отметке
        // контура ближайший уровень со смещением проверочной площади (см. TepActiveLevelResolver).
        // Уровни читаются один раз на весь показ.
        var levelResolver = new TepActiveLevelResolver(document, settings);

        var created = new List<long>();
        var createdByCode = new Dictionary<string, int>(StringComparer.Ordinal);
        var messages = new List<string>();
        var removed = 0;
        var degenerateContours = 0;
        var rejectedContours = 0;
        var rejected = new List<RejectedContour>();
        var reportedFloors = new HashSet<string>(StringComparer.Ordinal);

        using var transaction = new Transaction(document, "ТЭП: проверочные площади по контурам");
        try
        {
            transaction.Start();

            // На время создания проверочной геометрии предупреждения Revit (например, о повторяющихся
            // значениях «Марка») удаляются, а не разрешаются удалением элементов: иначе Revit откатывает
            // транзакцию целиком и проверочных элементов не остаётся.
            FailureHandlingOptions failureOptions = transaction.GetFailureHandlingOptions();
            failureOptions.SetFailuresPreprocessor(new TepWarningSuppressor());
            failureOptions.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(failureOptions);

            // Все проверочные элементы плагина живут в собственном рабочем наборе «ТЭП» (если модель
            // workshared): их можно скрыть/изолировать, не трогая рабочие наборы пользователя.
            TepWorksetScope workset = TepWorksetScope.Enter(document, messages);

            // Проверочные площади — обобщённые модели на типе позиции («ТЭП 777.NN»): перекрытие Revit
            // удаляет при конфликте пересечения с плитами модели, а обобщённую модель не трогает —
            // поэтому её видно и можно выделить. Тип создаётся один на код позиции этого показа.
            var categoryId = new ElementId(BuiltInCategory.OST_GenericModel);
            var types = new Dictionary<string, DirectShapeType?>(StringComparer.Ordinal);
            foreach (TepCheckFloorArea area in areas)
            {
                if (types.ContainsKey(area.Code.Code)) continue;
                types[area.Code.Code] = TepDemoTypes.GetOrCreateVolumeType(document, categoryId, settings, area.Code, messages);
            }

            var writer = new TepCheckElementWriter(settings, messages);

            // Повторный показ заменяет предыдущую проверочную геометрию, а не копит её.
            removed = DeleteDemoPlates(document);

            foreach (TepCheckFloorArea area in areas
                         .OrderBy(item => item.FloorNumber)
                         .ThenBy(item => item.Code.Code, StringComparer.Ordinal))
            {
                TepFloorContour contour = area.Contour;
                if (contour.OuterContours.Count == 0)
                {
                    ReportFloor(messages, reportedFloors, contour.FloorNumber,
                        "Этаж " + FloorNumberParser.Format(contour.FloorNumber) + " (" + area.Code.Code
                        + "): у контура нет внешних границ.");
                    continue;
                }

                TepActiveLevelPlacement? placement = levelResolver.Resolve(
                    contour.FloorNumber, levelName: null, contour.ElevationMeters);
                if (placement is null)
                {
                    ReportFloor(messages, reportedFloors, contour.FloorNumber,
                        "Этаж " + FloorNumberParser.Format(contour.FloorNumber) + " (" + area.Code.Code
                        + "): в активном документе нет уровня с этим номером — контур из связи показать нельзя.");
                    continue;
                }

                if (placement.IsApproximate)
                {
                    ReportFloor(messages, reportedFloors, contour.FloorNumber, ApproximateMessage(contour.FloorNumber, placement));
                }

                if (types[area.Code.Code] is not DirectShapeType plateType) continue;

                // Проверочная площадь ставится на отметку контура (плита из связи может быть выше/ниже
                // выбранного уровня) и чуть выше неё, чтобы её было видно в модели.
                double zFeet = placement.Level.Elevation + placement.OffsetMeters * FeetPerMeter + 0.02 / 0.3048;
                foreach (IReadOnlyList<TepPoint2> polygon in contour.OuterContours)
                {
                    if (!TryCreatePlate(
                            document, plateType, zFeet, polygon, area, corpus, workset, writer, out long elementId, out string? error))
                    {
                        if (error is null)
                        {
                            degenerateContours++;
                        }
                        else
                        {
                            rejectedContours++;
                            rejected.Add(new RejectedContour(contour.FloorNumber, polygon, error));
                        }

                        continue;
                    }

                    created.Add(elementId);
                    createdByCode[area.Code.Code] = createdByCode.TryGetValue(area.Code.Code, out int count) ? count + 1 : 1;
                }
            }

            transaction.Commit();

            // Проверка после фиксации: Revit может удалить созданные элементы при разрешении
            // конфликтов (пересечения и т. п.) — тогда выделять их в модели нельзя. Оставляем только
            // реально существующие id, а расхождение пишем в сообщения прогона.
            var existingCreated = new List<long>(created.Count);
            var lost = new List<long>();
            foreach (long createdId in created)
            {
                if (document.GetElement(createdId.ToElementId()) is null) lost.Add(createdId);
                else existingCreated.Add(createdId);
            }

            if (lost.Count > 0)
            {
                messages.Add("Revit удалил созданные проверочные элементы (" + lost.Count + "): "
                             + string.Join(", ", lost) + " — вероятно, из-за пересечений; выделить их нельзя.");
                created.Clear();
                created.AddRange(existingCreated);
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

            return new TepContourDemoResult(error: "Не удалось создать проверочную площадь: " + exception.Message);
        }

        if (removed > 0) messages.Add("Предыдущая проверочная геометрия заменена (удалено: " + removed + ").");
        if (createdByCode.Count > 0)
        {
            messages.Add("Созданы проверочные площади по позициям: " + string.Join(", ", createdByCode
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + " — " + pair.Value)) + ".");
        }

        if (degenerateContours > 0) messages.Add("Пропущено контуров (вырожденные/незамкнутые): " + degenerateContours + ".");
        if (rejectedContours > 0)
        {
            string? dumpPath = WriteRejectedContours(rejected, corpus);
            messages.Add("Revit не принял контуров: " + rejectedContours
                         + " (причина: " + rejected[0].Error + ")"
                         + (dumpPath is null ? "." : "; точки контуров сохранены в лог: " + dumpPath));
        }

        if (created.Count == 0 && degenerateContours == 0 && rejectedContours == 0)
            messages.Add("Контуры пустые — создавать нечего.");

        return new TepContourDemoResult(created, messages);
    }

    /// <summary>
    ///     Сообщение об этаже (пропуск контура, приблизительное размещение) — один раз на этаж, чтобы
    ///     одинаковые контуры разных позиций не повторяли его в сообщениях прогона.
    /// </summary>
    private static void ReportFloor(List<string> messages, HashSet<string> reportedFloors, int floorNumber, string message)
    {
        if (reportedFloors.Add(floorNumber.ToString(CultureInfo.InvariantCulture))) messages.Add(message);
    }

    /// <summary>
    ///     Удаляет все проверочные площади, созданные плагином в документе.
    /// </summary>
    /// <param name="document">Активный документ.</param>
    public TepContourDemoResult RemoveAll(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (document.IsReadOnly)
            return new TepContourDemoResult(error: "Активный документ открыт только для чтения — удалять нечего.");

        var removed = 0;
        var messages = new List<string>();
        using var transaction = new Transaction(document, "ТЭП: удаление проверочных площадей");
        try
        {
            transaction.Start();

            // Удаление проверочной геометрии идёт через failure-препроцессор: у элементов плагина бывают
            // объединения с элементами модели, и ошибки их сохранения иначе откатывают транзакцию.
            FailureHandlingOptions failureOptions = transaction.GetFailureHandlingOptions();
            failureOptions.SetFailuresPreprocessor(new TepWarningSuppressor());
            failureOptions.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(failureOptions);

            removed = DeleteDemoPlates(document);
            TepDemoTypes.DeleteUnusedTypes(document, messages);
            TransactionStatus status = transaction.Commit();
            if (status != TransactionStatus.Committed)
            {
                return new TepContourDemoResult(
                    error: "Не удалось удалить проверочную геометрию: Revit откатил транзакцию (" + status + ").");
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
                // см. выше
            }

            return new TepContourDemoResult(error: "Не удалось удалить проверочную геометрию: " + exception.Message);
        }

        messages.Insert(0,
            removed == 0 ? "Проверочной геометрии в документе нет." : "Удалено проверочных элементов: " + removed + ".");
        return new TepContourDemoResult(Array.Empty<long>(), messages);
    }

    /// <summary>
    ///     Создаёт проверочную площадь по полигону на отметке <paramref name="zFeet" />, пробуя
    ///     безопасные варианты контура: Revit иногда отклоняет корректный с виду контур, а тот же контур
    ///     с обратным обходом или после чистки вершин принимает. Возвращает <see langword="false" /> с
    ///     <paramref name="error" /> = null для вырожденного контура и с текстом ошибки, если Revit
    ///     отклонил все варианты.
    /// </summary>
    /// <param name="document">Активный документ (внутри транзакции).</param>
    /// <param name="plateType">Тип площади позиции («ТЭП 777.NN») с её кодом по классификатору.</param>
    /// <param name="zFeet">Отметка площади в футах.</param>
    /// <param name="polygon">Полигон контура в метрах.</param>
    /// <param name="area">
    ///     Проверочная площадь: код позиции и расчётная величина, которая пишется на элемент
    ///     (Demo_Длина элемента, Demo_Примечание, описание, корпус/этаж/подземная часть).
    /// </param>
    /// <param name="corpus">Корпус расчёта для «Марки» площади; может быть <see langword="null" />.</param>
    /// <param name="workset">Рабочий набор «ТЭП».</param>
    /// <param name="writer">Писатель служебных параметров проверочного элемента.</param>
    /// <param name="elementId">Id созданной площади.</param>
    /// <param name="error">Причина, по которой Revit отклонил все варианты контура; <see langword="null" /> — контур вырожден.</param>
    private static bool TryCreatePlate(
        Document document,
        DirectShapeType plateType,
        double zFeet,
        IReadOnlyList<TepPoint2> polygon,
        TepCheckFloorArea area,
        string? corpus,
        TepWorksetScope workset,
        TepCheckElementWriter writer,
        out long elementId,
        out string? error)
    {
        elementId = 0;
        error = null;
        string? lastError = null;

        foreach (IReadOnlyList<TepPoint2> candidate in BuildCandidates(polygon))
        {
            CurveLoop? loop = BuildCurveLoop(candidate, zFeet);
            if (loop is null) continue;

            try
            {
                Solid solid = GeometryCreationUtilities.CreateExtrusionGeometry(
                    new List<CurveLoop> { loop }, XYZ.BasisZ, 0.1 / 0.3048);
                DirectShape plate = DirectShape.CreateElement(document, plateType.Category.Id);
                plate.SetTypeId(plateType.Id);
                plate.SetShape(new GeometryObject[] { solid });
                writer.Apply(plate, area.Code, area.Value, area.Unit, corpus, area.FloorNumber, area.IsUnderground);
                plate.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.Set(TepContourDemo.PlateCommentsMarker);
                // «Марка» должна быть уникальной: на повторяющиеся значения Revit выдаёт предупреждение
                // и откатывает транзакцию — проверочная геометрия исчезала бы сразу после создания.
                plate.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.Set(TepContourDemo.BuildMark(area.Code, corpus, plate.Id));
                workset.Apply(plate);
                elementId = plate.Id.ToLong();
                return true;
            }
            catch (Exception exception)
            {
                lastError = exception.Message;
            }
        }

        error = lastError;
        return false;
    }

    /// <summary>
    ///     Варианты контура для создания площади: исходный, обратный обход и очищенный полигон (без
    ///     повторов и коллинеарных вершин) в обоих направлениях. Обратный обход — обход по тем же
    ///     точкам, поэтому площадь и периметр не меняются.
    /// </summary>
    private static IEnumerable<IReadOnlyList<TepPoint2>> BuildCandidates(IReadOnlyList<TepPoint2> polygon)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (IReadOnlyList<TepPoint2> candidate in new[]
                 {
                     polygon,
                     Reversed(polygon),
                     Cleaned(polygon),
                     Reversed(Cleaned(polygon))
                 })
        {
            if (candidate.Count < 3) continue;
            string key = PolygonKey(candidate);
            if (!seen.Add(key)) continue;
            yield return candidate;
        }
    }

    private static IReadOnlyList<TepPoint2> Reversed(IReadOnlyList<TepPoint2> polygon)
    {
        var reversed = polygon.ToList();
        reversed.Reverse();
        return reversed;
    }

    /// <summary>
    ///     Очищенный вариант контура: чистка повторов и вершин на прямых — общая с Core
    ///     (<see cref="TepContourUnion.CleanOuterContour" />), чтобы варианты создания площади не
    ///     расходились с тем контуром, по которому посчитаны площадь и периметр.
    /// </summary>
    private static IReadOnlyList<TepPoint2> Cleaned(IReadOnlyList<TepPoint2> polygon) =>
        TepContourUnion.CleanOuterContour(polygon);

    private static string PolygonKey(IReadOnlyList<TepPoint2> polygon)
    {
        var builder = new StringBuilder(polygon.Count * 12);
        foreach (TepPoint2 point in polygon)
        {
            builder.Append(point.X.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                .Append(point.Y.ToString("R", CultureInfo.InvariantCulture)).Append(';');
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Сохраняет точки контуров, которые Revit не принял, в лог плагина: по ним можно воспроизвести
    ///     ошибку без повторного чтения модели. Возвращает путь к файлу или <see langword="null" />,
    ///     если записать не удалось.
    /// </summary>
    private static string? WriteRejectedContours(IReadOnlyList<RejectedContour> contours, string? corpus)
    {
        try
        {
            string directory = Path.Combine(BimContourPaths.ForPlugin(TepConstants.PluginName), "logs");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(
                directory,
                "contour-rejected-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json");

            var builder = new StringBuilder();
            builder.Append("{\"corpus\":\"").Append(Escape(corpus ?? string.Empty)).Append("\",\"contours\":[");
            for (var index = 0; index < contours.Count; index++)
            {
                RejectedContour contour = contours[index];
                if (index > 0) builder.Append(',');
                builder.Append("{\"floor\":").Append(contour.FloorNumber.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"error\":\"").Append(Escape(contour.Error)).Append("\",\"points\":[");
                for (var pointIndex = 0; pointIndex < contour.Polygon.Count; pointIndex++)
                {
                    if (pointIndex > 0) builder.Append(',');
                    builder.Append('[').Append(contour.Polygon[pointIndex].X.ToString("R", CultureInfo.InvariantCulture))
                        .Append(',').Append(contour.Polygon[pointIndex].Y.ToString("R", CultureInfo.InvariantCulture)).Append(']');
                }

                builder.Append("]}");
            }

            builder.Append("]}");
            File.WriteAllText(path, builder.ToString(), Encoding.UTF8);
            return path;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");

    /// <summary>
    ///     Удаляет проверочные площади: одним вызовом <see cref="Document.Delete(System.Collections.Generic.ICollection{ElementId})" />,
    ///     при ошибке — по одному (удаление по одному в большой модели слишком медленное).
    /// </summary>
    private static int DeleteDemoPlates(Document document)
    {
        var ids = new List<ElementId>();
        foreach (Floor floor in new FilteredElementCollector(document).OfClass(typeof(Floor)).Cast<Floor>())
        {
            if (IsDemoFloor(floor)) ids.Add(floor.Id);
        }

        foreach (DirectShape shape in new FilteredElementCollector(document).OfClass(typeof(DirectShape)).Cast<DirectShape>())
        {
            if (IsDemoPlate(shape)) ids.Add(shape.Id);
        }

        if (ids.Count == 0) return 0;
        try
        {
            return document.Delete(ids).Count;
        }
        catch (Exception)
        {
            // Массовое удаление не прошло — удаляем по одному.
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
                // Перекрытие уже удалено — не повод падать.
            }
        }

        return removed;
    }

    private static bool IsDemoFloor(Floor floor)
    {
        try
        {
            Parameter? comments = floor.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            return comments is not null && comments.StorageType == StorageType.String
                                       && string.Equals(comments.AsString(), TepContourDemo.CommentsMarker, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Проверочная площадь — обобщённая модель, созданная плагином.</summary>
    private static bool IsDemoPlate(DirectShape shape)
    {
        try
        {
            Parameter? comments = shape.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            return comments is not null && comments.StorageType == StorageType.String
                   && string.Equals(comments.AsString(), TepContourDemo.PlateCommentsMarker, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Сообщение о приблизительном размещении проверочной площади: уровня этажа в активном документе
    ///     нет, площадь поставлена на ближайший уровень со смещением (плита КР из связи при модели АР).
    /// </summary>
    private static string ApproximateMessage(int floorNumber, TepActiveLevelPlacement placement) =>
        "Этаж " + FloorNumberParser.Format(floorNumber)
        + ": в активном документе нет уровня с этим номером — проверочная площадь построена на уровне «"
        + placement.Level.Name + "» со смещением " + TepValueText.Number(placement.OffsetMeters) + " м.";

    private static CurveLoop? BuildCurveLoop(IReadOnlyList<TepPoint2> polygon, double zFeet = 0)
    {
        if (polygon.Count < 3) return null;

        var points = new List<XYZ>(polygon.Count + 1);
        foreach (TepPoint2 point in polygon)
        {
            if (double.IsNaN(point.X) || double.IsNaN(point.Y) || double.IsInfinity(point.X) || double.IsInfinity(point.Y)) return null;
            var xyz = new XYZ(point.X * FeetPerMeter, point.Y * FeetPerMeter, zFeet);
            if (points.Count > 0 && Distance(points[points.Count - 1], xyz) < PointToleranceMeters) continue;
            points.Add(xyz);
        }

        if (points.Count > 0 && Distance(points[0], points[points.Count - 1]) < PointToleranceMeters) points.RemoveAt(points.Count - 1);
        if (points.Count < 3) return null;

        var loop = new CurveLoop();
        try
        {
            for (var index = 0; index < points.Count; index++)
            {
                XYZ current = points[index];
                XYZ next = points[(index + 1) % points.Count];
                if (Distance(current, next) < PointToleranceMeters) continue;
                loop.Append(Line.CreateBound(current, next));
            }
        }
        catch (Exception)
        {
            return null;
        }

        return loop.IsOpen() ? null : loop;
    }

    private static double Distance(XYZ first, XYZ second) =>
        Math.Sqrt((first.X - second.X) * (first.X - second.X) + (first.Y - second.Y) * (first.Y - second.Y));

    /// <summary>Контур этажа, который Revit не принял: для сообщения и дампа в лог.</summary>
    private sealed class RejectedContour
    {
        public RejectedContour(int floorNumber, IReadOnlyList<TepPoint2> polygon, string error)
        {
            FloorNumber = floorNumber;
            Polygon = polygon;
            Error = error;
        }

        public int FloorNumber { get; }

        public IReadOnlyList<TepPoint2> Polygon { get; }

        public string Error { get; }
    }
}
