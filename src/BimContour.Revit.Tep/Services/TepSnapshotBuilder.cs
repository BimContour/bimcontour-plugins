using System.Globalization;
using Autodesk.Revit.UI;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Собирает снимок модели для расчёта ТЭП: активный документ и его загруженные связи (включая
///     вложенные), их уровни и экземпляры модельных категорий. Работает только на чтение: ни одной
///     транзакции и ни одной записи в модель. Геометрия читается минимально: габаритный ящик
///     элемента (<c>Element.get_BoundingBox</c>), ось стены без солидной геометрии и — только
///     у перекрытий, крыш и фундаментных плит — одна горизонтальная грань для контура-фолбэка. Сбор идёт на
///     Revit-потоке внутри одного вызова. В снимок входят документы в порядке «активный первым,
///     затем связи»; ключ документа — «путь|заголовок», по нему Core различает источники элементов.
/// </summary>
/// <remarks>
///     Один проход по элементам без вложенных коллекторов и без LINQ по модели: в реальных моделях
///     объект это ~70–110 тыс. экземпляров. Данные типа (имя, семейство, код по классификатору) читаются
///     один раз на тип и кэшируются, категория (имя и вид элемента) — один раз на категорию. Ошибка
///     чтения одного элемента не прерывает прогон: элемент пропускается и попадает в предупреждение.
///     Ошибка чтения связи тоже не прерывает прогон: связь пропускается с предупреждением. Контур
///     элемента (<see cref="TepElementRecord.Footprint" />) необязателен: ошибка его чтения даёт
///     <see langword="null" />, а элемент остаётся в снимке с отметками и параметрами.
/// </remarks>
public sealed class TepSnapshotBuilder
{
    /// <summary>
    ///     Максимальная глубина вложенности связей (число переходов «документ → связь»): активный
    ///     документ, его связи, связи связей и ещё один уровень. Глубже не читается — в проектной
    ///     модели такой вложенности нет, а случайный цикл связей уже отсекается по ключу документа.
    /// </summary>
    private const int MaxLinkDepth = 3;

    /// <summary>Как часто проверять отмену внутри прохода по элементам.</summary>
    private const int CancellationCheckStep = 2000;

    /// <summary>Ключ активного документа, если у него не прочитались ни путь, ни заголовок.</summary>
    private const string EmptyDocumentKey = "активный документ";

    /// <summary>Имя связи, если ни имя экземпляра, ни имя типа связи не прочитались.</summary>
    private const string FallbackLinkName = "связь";

    /// <summary>Вид элемента по стабильному BuiltInCategory — основной способ сопоставления.</summary>
    private static readonly Dictionary<long, TepElementKind> KindByBuiltInCategory = new()
    {
        [(long)BuiltInCategory.OST_Walls] = TepElementKind.Wall,
        [(long)BuiltInCategory.OST_Floors] = TepElementKind.Floor,
        [(long)BuiltInCategory.OST_Roofs] = TepElementKind.Roof,
        [(long)BuiltInCategory.OST_Columns] = TepElementKind.Column,
        [(long)BuiltInCategory.OST_StructuralColumns] = TepElementKind.Column,
        [(long)BuiltInCategory.OST_StructuralFraming] = TepElementKind.Beam,
        [(long)BuiltInCategory.OST_StructuralFoundation] = TepElementKind.FoundationSlab,
        [(long)BuiltInCategory.OST_Parking] = TepElementKind.Parking,
        [(long)BuiltInCategory.OST_Rooms] = TepElementKind.Room,
        [(long)BuiltInCategory.OST_CurtainWallPanels] = TepElementKind.CurtainPanel
    };

    /// <summary>
    ///     Вид элемента по локализованному имени категории — запасной способ на случай, если
    ///     BuiltInCategory в документе не совпал (нестандартная категория или другая локализация).
    ///     Модели русские, поэтому русские имена — основные, английские — страховка.
    /// </summary>
    private static readonly Dictionary<string, TepElementKind> KindByCategoryName =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Стены"] = TepElementKind.Wall,
            ["Walls"] = TepElementKind.Wall,
            ["Перекрытия"] = TepElementKind.Floor,
            ["Floors"] = TepElementKind.Floor,
            ["Крыши"] = TepElementKind.Roof,
            ["Кровля"] = TepElementKind.Roof,
            ["Roofs"] = TepElementKind.Roof,
            ["Несущие колонны"] = TepElementKind.Column,
            ["Колонны"] = TepElementKind.Column,
            ["Columns"] = TepElementKind.Column,
            ["Structural Columns"] = TepElementKind.Column,
            ["Каркас несущий"] = TepElementKind.Beam,
            ["Structural Framing"] = TepElementKind.Beam,
            ["Фундамент несущей конструкции"] = TepElementKind.FoundationSlab,
            ["Structural Foundations"] = TepElementKind.FoundationSlab,
            ["Помещения"] = TepElementKind.Room,
            ["Rooms"] = TepElementKind.Room,
            ["Панели витража"] = TepElementKind.CurtainPanel,
            ["Curtain Wall Panels"] = TepElementKind.CurtainPanel,
            ["Curtain Panels"] = TepElementKind.CurtainPanel
        };

    /// <summary>Категория экземпляров связей: их элементы приходят из связанных документов.</summary>
    private static readonly long LinkCategoryId = (long)BuiltInCategory.OST_RvtLinks;

    /// <summary>
    ///     Собирает снимок модели активного документа и его загруженных связей.
    /// </summary>
    /// <param name="uiDocument">UI-документ, для которого считается ТЭП; читается на Revit-потоке.</param>
    /// <param name="settings">Настройки расчёта: имена параметров этажа, подземной части, кода и категории парковки.</param>
    /// <param name="progress">Необязательный прогресс: три крупных этапа и счётчик обработанных документов.</param>
    /// <param name="cancellationToken">
    ///     Отмена между документами и каждые <see cref="CancellationCheckStep" /> элементов; отмена
    ///     пробрасывается как <see cref="OperationCanceledException" />.
    /// </param>
    /// <returns>Снимок модели и предупреждения сборки (незагруженные/непрочитанные связи, элементы, уровни).</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="uiDocument" /> или <paramref name="settings" /> — <see langword="null" />.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    ///     Сбор отменён через <paramref name="cancellationToken" />.
    /// </exception>
    public TepCalculationInput Build(
        UIDocument uiDocument,
        TepSettings settings,
        IProgress<TepProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (uiDocument is null) throw new ArgumentNullException(nameof(uiDocument));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        cancellationToken.ThrowIfCancellationRequested();

        Document activeDocument = uiDocument.Document;
        var warnings = new List<string>();
        List<DocumentSource> sources = CollectDocuments(activeDocument, settings, warnings, cancellationToken);

        var levels = new List<TepLevelInfo>();
        var elements = new List<TepElementRecord>();

        progress?.Report(new TepProgress("Чтение уровней…", 0, sources.Count));
        for (var index = 0; index < sources.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DocumentSource source = sources[index];
            var levelStart = levels.Count;

            try
            {
                var unreadable = ReadLevels(source, settings, levels);
                if (unreadable > 0)
                {
                    warnings.Add("В документе «" + source.Info.Title + "» не удалось прочитать уровней: "
                        + unreadable.ToString(CultureInfo.InvariantCulture) + " — они не учтены.");
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception) when (source.Info.IsLinked)
            {
                // Связь, которую не удалось прочитать, — это пробел в данных, а не сбой всего прогона:
                // активный документ обязан прочитаться, иначе расчёт бессмыслен. Частично прочитанные
                // уровни связи откатываются, чтобы не смешивать неполные данные с полными.
                levels.RemoveRange(levelStart, levels.Count - levelStart);
                source.Levels.Clear();
                warnings.Add("Документ «" + source.Info.Title + "» не прочитан — его уровни не учтены.");
            }

            progress?.Report(new TepProgress("Чтение уровней…", index + 1, sources.Count));
        }

        for (var index = 0; index < sources.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DocumentSource source = sources[index];
            string message = "Чтение элементов: документ "
                + (index + 1).ToString(CultureInfo.InvariantCulture) + "/"
                + sources.Count.ToString(CultureInfo.InvariantCulture) + "…";
            progress?.Report(new TepProgress(message, index, sources.Count));

            int unreadableElements;
            try
            {
                List<TepElementRecord> documentElements = ReadElements(source, settings, cancellationToken, out unreadableElements);
                elements.AddRange(documentElements);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception) when (source.Info.IsLinked)
            {
                warnings.Add("Документ «" + source.Info.Title + "» не прочитан — его элементы не учтены.");
                continue;
            }

            if (unreadableElements > 0)
            {
                warnings.Add("В документе «" + source.Info.Title + "» не удалось прочитать элементов: "
                    + unreadableElements.ToString(CultureInfo.InvariantCulture) + " — они не учтены.");
            }

            progress?.Report(new TepProgress(message, index + 1, sources.Count));
        }

        var documents = new List<TepDocumentInfo>(sources.Count);
        foreach (DocumentSource source in sources) documents.Add(source.Info);

        progress?.Report(new TepProgress("Готово", sources.Count, sources.Count));

        return new TepCalculationInput(new TepModelSnapshot(documents, levels, elements), DistinctWarnings(warnings));
    }

    /// <summary>
    ///     Убирает повторяющиеся предупреждения, сохраняя порядок: несколько экземпляров одной
    ///     незагруженной связи дают одинаковый текст, и пользователю достаточно увидеть его один раз.
    /// </summary>
    private static IReadOnlyList<string> DistinctWarnings(List<string> warnings)
    {
        var distinct = new List<string>(warnings.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string warning in warnings)
        {
            if (seen.Add(warning)) distinct.Add(warning);
        }

        return distinct;
    }

    /// <summary>
    ///     Список документов прогона: активный первым, затем загруженные связи в порядке обхода в
    ///     ширину. Одинаковый документ читается один раз (дедупликация по пути и заголовку), поэтому
    ///     цикл связей или несколько экземпляров одной связи не дают дублей элементов. Незагруженная
    ///     связь попадает в предупреждения и пропускается.
    /// </summary>
    private static List<DocumentSource> CollectDocuments(
        Document activeDocument,
        TepSettings settings,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var sources = new List<DocumentSource>();
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        DocumentSource activeSource = CreateSource(activeDocument, isLinked: false, linkName: null, Array.Empty<Transform>());
        sources.Add(activeSource);
        seenKeys.Add(activeSource.Info.Key);

        if (!settings.IncludeLinkedDocuments) return sources;

        var pending = new Queue<PendingDocument>();
        pending.Enqueue(new PendingDocument(activeDocument, Array.Empty<Transform>(), depth: 0));

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PendingDocument parent = pending.Dequeue();
            if (parent.Depth >= MaxLinkDepth) continue;

            IReadOnlyList<RevitLinkInstance> links = ReadLinkInstances(parent.Document, warnings);
            foreach (RevitLinkInstance instance in links)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string linkName = ReadLinkName(parent.Document, instance);
                Document? linkDocument = ReadLinkDocument(instance, linkName, warnings);
                if (linkDocument is null) continue;

                Transform? transform = ReadLinkTransform(instance, linkName, warnings);
                if (transform is null) continue;

                var toActive = new List<Transform>(parent.ToActive.Count + 1);
                toActive.AddRange(parent.ToActive);
                toActive.Add(transform);

                DocumentSource source = CreateSource(linkDocument, isLinked: true, linkName, toActive);
                if (!seenKeys.Add(source.Info.Key)) continue;

                sources.Add(source);
                pending.Enqueue(new PendingDocument(linkDocument, toActive, parent.Depth + 1));
            }
        }

        return sources;
    }

    /// <summary>
    ///     Экземпляры связей документа. Список связей читается одним коллектором; если сам список
    ///     прочитать не удалось (документ закрывается), прогон продолжается без вложенных связей.
    /// </summary>
    private static IReadOnlyList<RevitLinkInstance> ReadLinkInstances(Document document, List<string> warnings)
    {
        try
        {
            return document.CollectElements()
                .OfClass<RevitLinkInstance>()
                .ToElements()
                .Cast<RevitLinkInstance>()
                .ToList();
        }
        catch (Exception)
        {
            warnings.Add("Список связей документа «" + ReadDocumentTitle(document) + "» не прочитан — вложенные связи не учтены.");
            return Array.Empty<RevitLinkInstance>();
        }
    }

    /// <summary>
    ///     Связанный документ экземпляра связи или <see langword="null" />, если связь не загружена.
    ///     Незагруженная связь — ожидаемая ситуация (её данные не учтены) и всегда попадает в
    ///     предупреждения, чтобы пользователь видел, почему в расчёте нет части модели.
    /// </summary>
    private static Document? ReadLinkDocument(RevitLinkInstance instance, string linkName, List<string> warnings)
    {
        try
        {
            Document? linkDocument = instance.GetLinkDocument();
            if (linkDocument is not null) return linkDocument;

            warnings.Add("Связь «" + linkName + "» не загружена — данные не учтены");
            return null;
        }
        catch (Exception)
        {
            warnings.Add("Связь «" + linkName + "» не прочитана — данные не учтены");
            return null;
        }
    }

    /// <summary>
    ///     Преобразование координат связанного документа в координаты активного документа
    ///     (<c>GetTotalTransform</c>). Для вложенной связи преобразование компонуется с цепочкой
    ///     родительских: сначала координаты дочернего документа переводятся в родительский, затем
    ///     цепочка ведёт их в активный документ.
    /// </summary>
    private static Transform? ReadLinkTransform(RevitLinkInstance instance, string linkName, List<string> warnings)
    {
        try
        {
            return instance.GetTotalTransform();
        }
        catch (Exception)
        {
            warnings.Add("Связь «" + linkName + "» не прочитана — данные не учтены");
            return null;
        }
    }

    /// <summary>
    ///     Описание документа прогона: экземпляр связи хранит имя, а идентичность документа — ключ
    ///     «путь|заголовок». Ключ вычисляется сразу, пока документ доступен в текущем контексте API.
    /// </summary>
    private static DocumentSource CreateSource(Document document, bool isLinked, string? linkName, IReadOnlyList<Transform> toActive)
    {
        string title = ReadDocumentTitle(document);
        string path = ReadDocumentPath(document);
        var info = new TepDocumentInfo(BuildDocumentKey(path, title), title, path, isLinked, linkName);
        return new DocumentSource(document, info, toActive);
    }

    /// <summary>
    ///     Ключ документа: путь и заголовок. В API Revit у <see cref="Document" /> нет собственного
    ///     уникального идентификатора, поэтому для несохранённого активного документа (у него пустой
    ///     путь) ключом остаётся заголовок, а если не прочитался и он — фиксированная подпись.
    /// </summary>
    private static string BuildDocumentKey(string path, string title)
    {
        if (path.Length > 0) return path + "|" + title;
        if (title.Length > 0) return title;
        return EmptyDocumentKey;
    }

    /// <summary>
    ///     Имя связи для предупреждений и интерфейса: имя экземпляра связи, затем имя типа связи.
    /// </summary>
    private static string ReadLinkName(Document hostDocument, RevitLinkInstance instance)
    {
        try
        {
            string? instanceName = instance.Name;
            if (!string.IsNullOrWhiteSpace(instanceName)) return instanceName!.Trim();
        }
        catch (Exception)
        {
            // Имя экземпляра не прочиталось — пробуем имя типа связи.
        }

        try
        {
            ElementId? typeId = instance.GetTypeId();
            if (typeId is not null && typeId != ElementId.InvalidElementId && typeId.ToLong() > 0)
            {
                string? typeName = typeId.ToElementOrDefault(hostDocument)?.Name;
                if (!string.IsNullOrWhiteSpace(typeName)) return typeName!.Trim();
            }
        }
        catch (Exception)
        {
            // Имя типа связи не прочиталось — остаётся запасное имя.
        }

        return FallbackLinkName;
    }

    /// <summary>
    ///     Читает уровни документа в снимок и в карту уровней документа (по id уровня — для
    ///     определения этажа и имени уровня элементов). Уровень без номера этажа не пропускается:
    ///     отметку для карты этажей даёт имя уровня, а номер ищется по параметру и по имени.
    /// </summary>
    /// <returns>Сколько уровней не удалось прочитать.</returns>
    private static int ReadLevels(DocumentSource source, TepSettings settings, List<TepLevelInfo> levels)
    {
        var unreadable = 0;
        string documentKey = source.Info.Key;

        foreach (Level level in source.Document.CollectElements().OfClass<Level>().ToElements().Cast<Level>())
        {
            try
            {
                string name = level.Name ?? string.Empty;
                double? elevation = ReadLevelElevation(level);
                int? floorNumber = ReadFloorNumber(FindParameter(level, settings.FloorParameterName))
                    ?? FloorNumberParser.ParseLevelName(name);

                levels.Add(new TepLevelInfo(documentKey, name, elevation, floorNumber));
                source.Levels[level.Id.ToLong()] = new LevelInfo(name, floorNumber);
            }
            catch (Exception)
            {
                unreadable++;
            }
        }

        return unreadable;
    }

    /// <summary>Отметка уровня в метрах; нечитаемая отметка остаётся <see langword="null" />.</summary>
    private static double? ReadLevelElevation(Level level)
    {
        try
        {
            return TepUnits.ToMeters(level.Elevation);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Один проход по экземплярам документа: модельные категории превращаются в записи снимка.
    ///     Итерация коллектора ленивая, поэтому список всех элементов модели не материализуется.
    /// </summary>
    /// <returns>Записи элементов документа; <paramref name="unreadable" /> — сколько элементов не прочитано.</returns>
    private static List<TepElementRecord> ReadElements(
        DocumentSource source,
        TepSettings settings,
        CancellationToken cancellationToken,
        out int unreadable)
    {
        var elements = new List<TepElementRecord>();
        Dictionary<long, CategoryInfo> categories = BuildCategoryMap(source.Document, settings);
        var types = new Dictionary<long, TypeInfo>();
        unreadable = 0;
        var done = 0;

        foreach (Element element in source.Document.CollectElements().WhereElementIsNotElementType())
        {
            done++;
            if (done % CancellationCheckStep == 0) cancellationToken.ThrowIfCancellationRequested();

            try
            {
                TepElementRecord? record = ReadElement(element, source, settings, categories, types);
                if (record is not null) elements.Add(record);
            }
            catch (Exception)
            {
                // Сломанный экземпляр (геометрия, параметр, категория) не должен ронять весь прогон.
                unreadable++;
            }
        }

        return elements;
    }

    /// <summary>
    ///     Читает один элемент в запись снимка или возвращает <see langword="null" />, если элемент не
    ///     относится к модельному набору (тип, аннотация, связь, элемент без категории).
    /// </summary>
    private static TepElementRecord? ReadElement(
        Element element,
        DocumentSource source,
        TepSettings settings,
        Dictionary<long, CategoryInfo> categories,
        Dictionary<long, TypeInfo> types)
    {
        // Экземпляры связей — это элементы-указатели на другие документы: их содержимое читается
        // отдельным документом прогона, а сам указатель в снимок не входит.
        if (element is RevitLinkInstance) return null;

        // Проверочные элементы, созданные самим плагином (перекрытия по контуру ГНС и стена периметра
        // НЧ), не должны попадать в снимок: иначе следующий расчёт учтёт их в контурах и высотах.
        if (IsPluginDemoElement(element)) return null;

        Category? category;
        try
        {
            category = element.Category;
        }
        catch (Exception)
        {
            return null;
        }

        if (category is null) return null;

        long categoryId = category.Id.ToLong();
        if (!categories.TryGetValue(categoryId, out CategoryInfo? categoryInfo))
        {
            categoryInfo = CreateCategoryInfo(category, categoryId, settings);
            categories[categoryId] = categoryInfo;
        }

        if (categoryInfo.IsSkipped) return null;

        TypeInfo type = ReadTypeInfo(source.Document, element, settings.TypeCodeParameterName, settings.CorpusParameterName, types);
        LevelInfo? level = FindLevel(element, source.Levels);
        int? floorNumber = ReadFloorNumber(FindParameter(element, settings.FloorParameterName)) ?? level?.FloorNumber;
        bool? underground = ReadUnderground(element, settings.UndergroundParameterName);
        (double? minZ, double? maxZ) = ReadZRange(element, source.ToActive);
        (double? area, double? volume) = ReadComputedQuantity(element, categoryInfo.Kind);

        // Код типа нужен до контура: у панелей витража геометрия не читается, если код не фасадный
        // (панелей в модели тысячи — чтение геометрии каждой заметно удорожает снимок).
        string? typeCode = type.Code ?? ReadTextParameter(element, settings.TypeCodeParameterName);
        IReadOnlyList<TepPoint2>? footprint = ReadFootprint(
            element, categoryInfo.Kind, settings, floorNumber, typeCode, source.ToActive);
        string? corpus = ReadCorpus(element, settings.CorpusParameterName) ?? type.Corpus;

        return new TepElementRecord(
            source.Info.Key,
            element.Id.ToLong(),
            categoryInfo.Name,
            categoryInfo.Kind,
            type.Name,
            type.FamilyName,
            typeCode,
            floorNumber,
            underground,
            level?.Name,
            minZ,
            maxZ,
            area,
            volume,
            footprint,
            corpus);
    }

    /// <summary>
    ///     Элемент создан самим плагином для проверки (проверочная площадь по контуру ГНС, стены
    ///     периметра НЧ/ПЧ — по плитам КР и по контуру ГНС, стены площади поверхности НЧ, проверочный
    ///     объём): помечен маркером в «Комментариях» и в снимок модели не входит. Тот же признак
    ///     использует подсчёт проверочных элементов для вкладки «Результаты».
    /// </summary>
    internal static bool IsPluginDemoElement(Element element)
    {
        try
        {
            Parameter? comments = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            string? value = comments?.AsString();
            return string.Equals(value, TepContourDemo.CommentsMarker, StringComparison.Ordinal)
                   || string.Equals(value, TepContourDemo.PlateCommentsMarker, StringComparison.Ordinal)
                   || string.Equals(value, TepPlinthPerimeterService.CommentsMarker, StringComparison.Ordinal)
                   || string.Equals(value, TepPlinthPerimeterService.UndergroundCommentsMarker, StringComparison.Ordinal)
                   || string.Equals(value, TepPlinthPerimeterService.ContourCommentsMarker, StringComparison.Ordinal)
                   || string.Equals(value, TepPlinthPerimeterService.ContourUndergroundCommentsMarker, StringComparison.Ordinal)
                   || string.Equals(value, TepPlinthPerimeterService.SurfaceCommentsMarker, StringComparison.Ordinal)
                   || string.Equals(value, TepFloorVolumeService.CommentsMarker, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Контур элемента в плане для геометрических методов Core: у стен — полоса по оси
    ///     (<see cref="TepFootprintReader.ReadWallFootprint" />), у панелей витража — проекция панели на
    ///     план (<see cref="TepFootprintReader.ReadPanelFootprint" />), у перекрытий, крыш и фундаментных
    ///     плит — горизонтальная грань геометрии (<see cref="TepFootprintReader.ReadHorizontalFootprint" />).
    ///     Фундаментная плита нужна контуру подземной части: площадь подземной части считается до неё
    ///     включительно. Остальные виды элементов контура не получают: их площадь и объём читаются из
    ///     параметров. Ошибка чтения контура не теряет элемент — контур необязателен.
    /// </summary>
    /// <param name="element">Элемент модели.</param>
    /// <param name="kind">Вид элемента в снимке.</param>
    /// <param name="settings">Настройки расчёта: по кодам фасада решается, читать ли геометрию панели.</param>
    /// <param name="floorNumber">Номер этажа элемента: для подземных этажей свои коды стен.</param>
    /// <param name="typeCode">Код классификатора типа элемента.</param>
    /// <param name="toActive">Цепочка преобразований документа в активный документ.</param>
    private static IReadOnlyList<TepPoint2>? ReadFootprint(
        Element element,
        TepElementKind kind,
        TepSettings settings,
        int? floorNumber,
        string? typeCode,
        IReadOnlyList<Transform> toActive)
    {
        switch (kind)
        {
            case TepElementKind.Wall:
                return element is Wall wall ? TepFootprintReader.ReadWallFootprint(wall, toActive) : null;
            case TepElementKind.CurtainPanel:
                // Панель витража даёт контур в плане — тонкую полосу проекции панели. Геометрия панелей
                // самая дорогая часть снимка (тысячи элементов), поэтому читается только у панелей,
                // прошедших фильтр кодов фасада; остальным контур не нужен.
                return TepWallCodeFilter.IsIncluded(typeCode, floorNumber, settings)
                    ? TepFootprintReader.ReadPanelFootprint(element, toActive)
                    : null;
            case TepElementKind.Floor:
            case TepElementKind.Roof:
            case TepElementKind.FoundationSlab:
                return TepFootprintReader.ReadHorizontalFootprint(element, toActive);
            default:
                return null;
        }
    }

    /// <summary>
    ///     Карта категорий документа: имя и вид элемента считаются один раз на категорию, поэтому
    ///     100 тыс. элементов не читают имя категории 100 тыс. раз.
    /// </summary>
    private static Dictionary<long, CategoryInfo> BuildCategoryMap(Document document, TepSettings settings)
    {
        var categories = new Dictionary<long, CategoryInfo>();
        foreach (Category category in document.Settings.Categories.EnumerateValues())
        {
            try
            {
                long categoryId = category.Id.ToLong();
                categories[categoryId] = CreateCategoryInfo(category, categoryId, settings);
            }
            catch (Exception)
            {
                // Категория без рабочего нативного указателя не может описывать элемент — пропускаем.
            }
        }

        return categories;
    }

    /// <summary>
    ///     Описание категории: модельная ли она (аннотации и служебные категории в снимок не входят)
    ///     и какой вид элемента ей соответствует. Сначала решает настройка «Парковка» (категория
    ///     машиномест задаётся пользователем), затем BuiltInCategory, затем локализованное имя.
    /// </summary>
    private static CategoryInfo CreateCategoryInfo(Category category, long categoryId, TepSettings settings)
    {
        try
        {
            string name = category.Name ?? string.Empty;
            var isSkipped = category.CategoryType != CategoryType.Model || categoryId == LinkCategoryId;
            TepElementKind kind = isSkipped ? TepElementKind.Other : ResolveKind(categoryId, name, settings);
            return new CategoryInfo(name, kind, isSkipped);
        }
        catch (Exception)
        {
            return CategoryInfo.Skipped;
        }
    }

    /// <summary>Вид элемента по категории: настройка парковки, BuiltInCategory, локализованное имя.</summary>
    private static TepElementKind ResolveKind(long categoryId, string categoryName, TepSettings settings)
    {
        string parkingCategoryName = settings.ParkingCategoryName;
        if (!string.IsNullOrWhiteSpace(parkingCategoryName)
            && string.Equals(categoryName.Trim(), parkingCategoryName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return TepElementKind.Parking;
        }

        if (KindByBuiltInCategory.TryGetValue(categoryId, out TepElementKind kind)) return kind;

        string trimmedName = categoryName.Trim();
        return trimmedName.Length > 0 && KindByCategoryName.TryGetValue(trimmedName, out kind)
            ? kind
            : TepElementKind.Other;
    }

    /// <summary>
    ///     Данные типа элемента: имя, семейство, код по классификатору и корпус. Кэш по id типа — в
    ///     модели 100 тыс. экземпляров приходятся на несколько тысяч типов. Id типа неположительный
    ///     (Revit 2022/2023 усекает большие id до отрицательных) не разыменовывается: тип считается
    ///     нечитаемым, как того требует Nice3point-безопасность id.
    /// </summary>
    private static TypeInfo ReadTypeInfo(
        Document document,
        Element element,
        string? codeParameterName,
        string? corpusParameterName,
        Dictionary<long, TypeInfo> cache)
    {
        ElementId? typeId;
        try
        {
            typeId = element.GetTypeId();
        }
        catch (Exception)
        {
            return TypeInfo.Empty;
        }

        if (typeId is null || typeId == ElementId.InvalidElementId) return TypeInfo.Empty;

        long typeValue = typeId.ToLong();
        if (typeValue <= 0) return TypeInfo.Empty;

        if (cache.TryGetValue(typeValue, out TypeInfo? cached)) return cached;

        TypeInfo info;
        try
        {
            ElementType? type = typeId.ToElementOrDefault<ElementType>(document);
            if (type is null || type.Id == element.Id)
            {
                // Элемент без типа или in-place семейство, у которого id типа совпадает с id экземпляра.
                info = TypeInfo.Empty;
            }
            else
            {
                info = new TypeInfo(
                    ReadTypeName(type),
                    ReadFamilyName(type),
                    ReadTextParameter(type, codeParameterName),
                    ReadCorpus(type, corpusParameterName));
            }
        }
        catch (Exception)
        {
            info = TypeInfo.Empty;
        }

        cache[typeValue] = info;
        return info;
    }

    /// <summary>Имя типоразмера.</summary>
    private static string? ReadTypeName(ElementType type)
    {
        try
        {
            return TrimmedOrNull(type.Name);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Имя семейства типа: у семейного типоразмера — имя семейства, у системного семейства
    ///     (стены, перекрытия, крыши) — имя семейства типа из Revit.
    /// </summary>
    private static string? ReadFamilyName(ElementType type)
    {
        try
        {
            if (type is FamilySymbol symbol) return TrimmedOrNull(symbol.Family?.Name);

            return TrimmedOrNull(type.FamilyName);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Уровень экземпляра по <see cref="Element.LevelId" />. Элемент без уровня (или с
    ///     неразрешимым уровнем) остаётся без имени уровня и без этажа из уровня.
    /// </summary>
    private static LevelInfo? FindLevel(Element element, Dictionary<long, LevelInfo> levels)
    {
        try
        {
            ElementId? levelId = element.LevelId;
            if (levelId is null || levelId == ElementId.InvalidElementId) return null;

            return levels.TryGetValue(levelId.ToLong(), out LevelInfo? level) ? level : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Номер этажа из параметра: у «Demo_Номер этажа» обычный текстовый тип, но допускается и
    ///     целое/дробное значение (тогда разбирается его отображаемая строка). Пустое или
    ///     нечисловое значение даёт <see langword="null" /> — сработает фолбэк на уровень.
    /// </summary>
    private static int? ReadFloorNumber(Parameter? parameter)
    {
        if (parameter is null || !parameter.HasValue) return null;

        try
        {
            switch (parameter.StorageType)
            {
                case StorageType.String:
                    return FloorNumberParser.ParseParameterValue(parameter.AsString());
                case StorageType.Integer:
                    return parameter.AsInteger();
                case StorageType.Double:
                    double number = parameter.AsDouble();
                    return Math.Abs(number - Math.Round(number)) < 1e-6
                        ? (int)Math.Round(number)
                        : FloorNumberParser.ParseParameterValue(parameter.AsValueString());
                default:
                    return null;
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Признак подземной части из «Demo_Подземная часть (0 или 1)». Параметр типа «Валюта» Revit
    ///     отдаёт в API как <see cref="StorageType.Double" />, поэтому значение читается через
    ///     <c>AsDouble</c> (целый параметр — через <c>AsInteger</c>). Отсутствующий или пустой
    ///     параметр даёт <see langword="null" />, а не «надземная».
    /// </summary>
    private static bool? ReadUnderground(Element element, string? parameterName)
    {
        Parameter? parameter = FindParameter(element, parameterName);
        if (parameter is null || !parameter.HasValue) return null;

        try
        {
            switch (parameter.StorageType)
            {
                case StorageType.Double:
                    return parameter.AsDouble() != 0;
                case StorageType.Integer:
                    return parameter.AsInteger() != 0;
                default:
                    return null;
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Габарит элемента по Z в метрах. Для активного документа достаточно <c>Min.Z</c>/<c>Max.Z</c>;
    ///     для связи восемь углов габарита переводятся цепочкой преобразований в координаты активного
    ///     документа, и уже из них берутся минимум и максимум — иначе высоты связей несравнимы.
    /// </summary>
    private static (double? MinZ, double? MaxZ) ReadZRange(Element element, IReadOnlyList<Transform> toActive)
    {
        BoundingBoxXYZ? box;
        try
        {
            box = element.get_BoundingBox(null);
        }
        catch (Exception)
        {
            return (null, null);
        }

        if (box is null) return (null, null);

        try
        {
            if (toActive.Count == 0) return (TepUnits.ToMeters(box.Min.Z), TepUnits.ToMeters(box.Max.Z));

            var minZ = double.PositiveInfinity;
            var maxZ = double.NegativeInfinity;

            for (var corner = 0; corner < 8; corner++)
            {
                XYZ point = TepFootprintReader.ApplyToActive(
                    new XYZ(
                        (corner & 1) == 0 ? box.Min.X : box.Max.X,
                        (corner & 2) == 0 ? box.Min.Y : box.Max.Y,
                        (corner & 4) == 0 ? box.Min.Z : box.Max.Z),
                    toActive);

                minZ = Math.Min(minZ, point.Z);
                maxZ = Math.Max(maxZ, point.Z);
            }

            return (TepUnits.ToMeters(minZ), TepUnits.ToMeters(maxZ));
        }
        catch (Exception)
        {
            return (null, null);
        }
    }

    /// <summary>
    ///     Площадь и объём из вычисляемых параметров Revit: у стен, перекрытий и крыш — площадь и
    ///     объём, у помещений — площадь (<c>ROOM_AREA</c>), у фундаментной плиты — площадь
    ///     (<c>HOST_AREA_COMPUTED</c>). Фундаментная плита — элемент класса
    ///     <see cref="Floor" /> в категории «Фундамент несущей конструкции», поэтому её вид —
    ///     <see cref="TepElementKind.FoundationSlab" />, а не <see cref="TepElementKind.Floor" />, и
    ///     площадь читается отдельной веткой. У остальных видов элементов значений нет: источники для
    ///     них появятся в геометрических методах следующих итераций.
    /// </summary>
    private static (double? Area, double? Volume) ReadComputedQuantity(Element element, TepElementKind kind)
    {
        switch (kind)
        {
            case TepElementKind.Wall:
            case TepElementKind.Floor:
            case TepElementKind.Roof:
                return (
                    ReadComputedDouble(element, BuiltInParameter.HOST_AREA_COMPUTED, TepUnits.ToSquareMeters),
                    ReadComputedDouble(element, BuiltInParameter.HOST_VOLUME_COMPUTED, TepUnits.ToCubicMeters));
            case TepElementKind.FoundationSlab:
                // Объём плиты для ТЭП не нужен: Core считает площадь фундаментной плиты.
                return (ReadComputedDouble(element, BuiltInParameter.HOST_AREA_COMPUTED, TepUnits.ToSquareMeters), null);
            case TepElementKind.Room:
                return (ReadComputedDouble(element, BuiltInParameter.ROOM_AREA, TepUnits.ToSquareMeters), null);
            default:
                return (null, null);
        }
    }

    /// <summary>Вычисляемый параметр элемента в единицах ТЭП; отсутствующий параметр даёт <see langword="null" />.</summary>
    private static double? ReadComputedDouble(Element element, BuiltInParameter builtInParameter, Func<double, double> convert)
    {
        try
        {
            Parameter? parameter = element.FindParameter(builtInParameter);
            if (parameter is null || !parameter.HasValue) return null;

            return convert(parameter.AsDouble());
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Корпус элемента из параметра корпуса. Обычно параметр текстовый, но допускается и
    ///     целое/дробное значение (тогда берётся его отображаемая строка): разделение ТЭП по корпусу
    ///     не должно теряться из-за типа хранения параметра. Пустое или нечисловое значение даёт
    ///     <see langword="null" /> — элемент попадёт в группу «Без корпуса».
    /// </summary>
    private static string? ReadCorpus(Element element, string? parameterName)
    {
        Parameter? parameter = FindParameter(element, parameterName);
        if (parameter is null || !parameter.HasValue) return null;

        try
        {
            switch (parameter.StorageType)
            {
                case StorageType.String:
                    return TrimmedOrNull(parameter.AsString());
                case StorageType.Integer:
                    return parameter.AsInteger().ToString(CultureInfo.InvariantCulture);
                case StorageType.Double:
                    return TrimmedOrNull(parameter.AsValueString())
                           ?? parameter.AsDouble().ToString(CultureInfo.InvariantCulture);
                default:
                    return TrimmedOrNull(parameter.AsValueString());
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Текстовый параметр элемента (имя или значение). Отсутствующий параметр, параметр другого
    ///     типа хранения и пустое значение дают <see langword="null" />.
    /// </summary>
    private static string? ReadTextParameter(Element element, string? parameterName)
    {
        Parameter? parameter = FindParameter(element, parameterName);
        if (parameter is null || !parameter.HasValue) return null;

        try
        {
            if (parameter.StorageType != StorageType.String) return null;

            return TrimmedOrNull(parameter.AsString());
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Параметр элемента по имени; пустое имя — это отсутствие настройки, а не ошибка. Чтение
    ///     защищено: параметр необязателен, и его сбой не должен терять элемент из снимка.
    /// </summary>
    private static Parameter? FindParameter(Element element, string? parameterName)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) return null;

        string name = parameterName!;
        try
        {
            return element.FindParameter(name);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Заголовок документа для снимка и предупреждений; нечитаемый заголовок — пустая строка.</summary>
    private static string ReadDocumentTitle(Document document)
    {
        try
        {
            return document.Title ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>Путь документа; у несохранённого активного документа он пустой.</summary>
    private static string ReadDocumentPath(Document document)
    {
        try
        {
            return document.PathName ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>Обрезает строку и превращает пустую в <see langword="null" />.</summary>
    private static string? TrimmedOrNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value!.Trim();

    /// <summary>Документ прогона: сам документ, его описание и цепочка преобразований в активный документ.</summary>
    private sealed class DocumentSource
    {
        public DocumentSource(Document document, TepDocumentInfo info, IReadOnlyList<Transform> toActive)
        {
            Document = document;
            Info = info;
            ToActive = toActive;
            Levels = new Dictionary<long, LevelInfo>();
        }

        /// <summary>Документ, из которого читаются уровни и элементы.</summary>
        public Document Document { get; }

        /// <summary>Описание документа для снимка и отчёта.</summary>
        public TepDocumentInfo Info { get; }

        /// <summary>Цепочка преобразований из координат документа в координаты активного документа.</summary>
        public IReadOnlyList<Transform> ToActive { get; }

        /// <summary>Уровни документа по id уровня: имя и номер этажа для элементов.</summary>
        public Dictionary<long, LevelInfo> Levels { get; }
    }

    /// <summary>Документ, у которого ещё не прочитаны вложенные связи.</summary>
    private sealed class PendingDocument
    {
        public PendingDocument(Document document, IReadOnlyList<Transform> toActive, int depth)
        {
            Document = document;
            ToActive = toActive;
            Depth = depth;
        }

        public Document Document { get; }

        public IReadOnlyList<Transform> ToActive { get; }

        public int Depth { get; }
    }

    /// <summary>Категория снимка: имя для отчёта, вид элемента и признак «в снимок не входит».</summary>
    private sealed class CategoryInfo
    {
        public static readonly CategoryInfo Skipped = new(string.Empty, TepElementKind.Other, isSkipped: true);

        public CategoryInfo(string name, TepElementKind kind, bool isSkipped)
        {
            Name = name;
            Kind = kind;
            IsSkipped = isSkipped;
        }

        public string Name { get; }

        public TepElementKind Kind { get; }

        public bool IsSkipped { get; }
    }

    /// <summary>Уровень в карте документа: имя и номер этажа.</summary>
    private sealed class LevelInfo
    {
        public LevelInfo(string name, int? floorNumber)
        {
            Name = name;
            FloorNumber = floorNumber;
        }

        public string Name { get; }

        public int? FloorNumber { get; }
    }

    /// <summary>Данные типа элемента, общие для всех его экземпляров.</summary>
    private sealed class TypeInfo
    {
        public static readonly TypeInfo Empty = new(null, null, null, null);

        public TypeInfo(string? name, string? familyName, string? code, string? corpus)
        {
            Name = name;
            FamilyName = familyName;
            Code = code;
            Corpus = corpus;
        }

        public string? Name { get; }

        public string? FamilyName { get; }

        public string? Code { get; }

        /// <summary>Корпус типа: запасной источник, если у экземпляра параметр не заполнен.</summary>
        public string? Corpus { get; }
    }
}
