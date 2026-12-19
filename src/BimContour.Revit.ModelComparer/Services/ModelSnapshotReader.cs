using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Models;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer.Services;

/// <summary>
///     Reads one open model into <see cref="ElementSnapshot" /> instances for the comparison. Only
///     the instances of the model categories are read; the noise categories (linked files, grids,
///     levels, imported objects) are left out, and element types never get a row of their own —
///     family and type are read as fields of the instance.
///     Every field is read best-effort: an unreadable field degrades to an empty value and the
///     element stays in the snapshot, so one broken element never fails the whole run. Read-only: no
///     transaction is opened and the model is never written. Runs on the Revit thread.
/// </summary>
public sealed class ModelSnapshotReader
{
    /// <summary>
    ///     The first words of the progress message of a linked-model read, «Чтение связи «…»». The
    ///     comparison service keeps its own phase text for the compared model itself and lets the link
    ///     step name the link, so the progress window shows which linked model is being read.
    /// </summary>
    internal const string LinkReadProgressPrefix = "Чтение связи";

    /// <summary>A link whose type name and whose instance name are both unreadable.</summary>
    private const string FallbackLinkName = "связь";

    private readonly ILogger<ModelSnapshotReader> _logger;
    private readonly ModelGeometryReader _geometryReader;

    /// <summary>Creates the snapshot reader.</summary>
    /// <param name="logger">The logger of unreadable elements, fields and linked models.</param>
    /// <param name="geometryReader">Reads the geometry fingerprint of each element.</param>
    public ModelSnapshotReader(ILogger<ModelSnapshotReader> logger, ModelGeometryReader geometryReader)
    {
        _logger = logger;
        _geometryReader = geometryReader;
    }

    /// <summary>
    ///     Reads every instance of the document's own model categories. The type data (family, type
    ///     name and the type-level code) is cached per type id, so a model with thousands of instances
    ///     of a few types resolves each type once. The elements of the loaded linked models are read by
    ///     <see cref="ReadWithLinks" />, not here.
    /// </summary>
    /// <param name="document">The document to read; the caller guarantees the Revit thread.</param>
    /// <param name="codeParameterName">
    ///     The classification code parameter name: read from the element type first, then from the
    ///     instance as a fallback. An empty name reads no code.
    /// </param>
    /// <param name="progress">
    ///     Optional progress: the phase message and the processed/total element counts, reported once
    ///     per <see cref="ModelComparerConstants.ProgressStep" /> elements.
    /// </param>
    /// <param name="includeGeometry">
    ///     Whether the geometry fingerprint of every element is read as well. It is a separate,
    ///     parameter-independent dimension of the comparison and makes the run slower.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="document" /> or <paramref name="codeParameterName" /> is <see langword="null" />.
    /// </exception>
    public IReadOnlyList<ElementSnapshot> Read(
        Document document,
        string codeParameterName,
        Action<string, int, int>? progress = null,
        bool includeGeometry = false)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (codeParameterName is null) throw new ArgumentNullException(nameof(codeParameterName));

        return Read(
            document,
            codeParameterName.Trim(),
            sourceKey: null,
            sourceName: null,
            progress,
            includeGeometry);
    }

    /// <summary>
    ///     Reads the snapshot of one document and, when <paramref name="includeLinkedElements" /> is
    ///     set, the elements of its loaded directly linked models. A link is identified by its type:
    ///     every <see cref="RevitLinkInstance" /> of one type shares the same linked document, so the
    ///     document is read once. A link is the source of its elements only while it is loaded: an
    ///     unloaded link is reported with <see cref="LinkSnapshotInfo.IsLoaded" /> cleared and adds no
    ///     elements. Nested links of a linked model are not walked, and a link that fails to read is
    ///     logged and adds no elements, so one broken link never fails the run. Read-only and on the
    ///     Revit thread, like <see cref="Read" />.
    /// </summary>
    /// <param name="document">The document to read; the caller guarantees the Revit thread.</param>
    /// <param name="codeParameterName">
    ///     The classification code parameter name. It is read in each document by that document's own
    ///     parameters and category settings, so a linked model carries its own code values.
    /// </param>
    /// <param name="includeLinkedElements">
    ///     Whether the elements of the loaded linked models take part in the snapshot.
    /// </param>
    /// <param name="progress">
    ///     Optional progress: the phase message and the processed/total element counts. The read of a
    ///     linked model reports «Чтение связи «{name}»» with the counts of that model's elements.
    /// </param>
    /// <param name="includeGeometry">
    ///     Whether the geometry fingerprint of every element is read as well. The linked models are read
    ///     with the same option as the compared one.
    /// </param>
    /// <returns>
    ///     The snapshot of the document: its own elements, the elements of its loaded links when they
    ///     were read and the list of every direct link found.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="document" /> or <paramref name="codeParameterName" /> is <see langword="null" />.
    /// </exception>
    public SnapshotReadResult ReadWithLinks(
        Document document,
        string codeParameterName,
        bool includeLinkedElements,
        Action<string, int, int>? progress = null,
        bool includeGeometry = false)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (codeParameterName is null) throw new ArgumentNullException(nameof(codeParameterName));

        var ownElements = Read(document, codeParameterName, progress, includeGeometry);
        if (!includeLinkedElements) return new SnapshotReadResult(ownElements, Array.Empty<LinkSnapshotInfo>());

        var elements = new List<ElementSnapshot>(ownElements);
        var links = ReadLinks(document, codeParameterName.Trim(), elements, progress, includeGeometry);
        LogLinksSummary(document, links, elements.Count - ownElements.Count);

        return new SnapshotReadResult(elements, links);
    }

    /// <summary>
    ///     Reads every direct link of the document once per link type: the elements of a loaded link are
    ///     appended to <paramref name="elements" /> with the link identity on each snapshot, and the
    ///     link itself is reported loaded or unloaded. A failure of the link walk itself keeps the run
    ///     alive: the links read so far are reported and the comparison continues without the rest.
    /// </summary>
    private List<LinkSnapshotInfo> ReadLinks(
        Document document,
        string parameterName,
        List<ElementSnapshot> elements,
        Action<string, int, int>? progress,
        bool includeGeometry)
    {
        var links = new List<LinkSnapshotInfo>();
        var seenTypeIds = new HashSet<long>();

        try
        {
            foreach (var instance in document.CollectElements().OfClass<RevitLinkInstance>().ToElements().Cast<RevitLinkInstance>())
            {
                if (!TryReadLinkType(instance, out var typeId, out var typeValue)) continue;
                if (!seenTypeIds.Add(typeValue)) continue;

                var name = ReadLinkName(document, typeId, instance);
                var sourceKey = SourceKeyOf(name);
                var sourceName = name.Trim();

                var linkDocument = ResolveLinkDocument(document, typeId, instance, sourceName);
                links.Add(linkDocument is null
                    ? new LinkSnapshotInfo(sourceKey, sourceName, false, 0)
                    : ReadLink(sourceKey, sourceName, linkDocument, parameterName, elements, progress, includeGeometry));
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "ModelComparer: список связей модели «{Title}» прочитан не полностью — сравнение продолжено с найденными связями.",
                ReadTitle(document));
        }

        return links;
    }

    /// <summary>
    ///     Reads the elements of one loaded link. A failure of the linked document read is logged and
    ///     reported as a loaded link with zero elements: losing one link must not lose the run.
    /// </summary>
    private LinkSnapshotInfo ReadLink(
        string sourceKey,
        string sourceName,
        Document linkDocument,
        string parameterName,
        List<ElementSnapshot> elements,
        Action<string, int, int>? progress,
        bool includeGeometry)
    {
        try
        {
            var linkElements = Read(
                linkDocument,
                parameterName,
                sourceKey,
                sourceName,
                LinkProgressReporter(progress, sourceName),
                includeGeometry);

            elements.AddRange(linkElements);
            return new LinkSnapshotInfo(sourceKey, sourceName, true, linkElements.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "ModelComparer: связанная модель «{SourceName}» не прочитана — её элементы не вошли в сравнение.",
                sourceName);

            return new LinkSnapshotInfo(sourceKey, sourceName, true, 0);
        }
    }

    /// <summary>
    ///     Reads the elements of one document into its snapshot. The read is shared by the compared
    ///     model itself and by every loaded link: the source identity is stamped on every snapshot, so
    ///     the Core comparator pairs elements of one link only with the same link of the other version.
    /// </summary>
    private IReadOnlyList<ElementSnapshot> Read(
        Document document,
        string parameterName,
        string? sourceKey,
        string? sourceName,
        Action<string, int, int>? progress,
        bool includeGeometry)
    {
        var categoryIds = ResolveModelCategoryIds(document);
        if (categoryIds.Count == 0)
        {
            _logger.LogWarning("ModelComparer: в документе нет модельных категорий — снимок пуст.");
            return Array.Empty<ElementSnapshot>();
        }

        var elements = document.CollectElements()
            .WherePasses(new ElementMulticategoryFilter(categoryIds))
            .Instances()
            .ToElements();

        var typeCache = new Dictionary<long, TypeData>();
        var snapshots = new List<ElementSnapshot>(elements.Count);
        var total = elements.Count;
        var progressMessage = ProgressMessage(document);

        progress?.Invoke(progressMessage, 0, total);

        var done = 0;
        foreach (var element in elements)
        {
            snapshots.Add(ReadSnapshot(document, element, parameterName, typeCache, sourceKey, sourceName, includeGeometry));

            done++;
            if (done % ModelComparerConstants.ProgressStep == 0 || done == total)
                progress?.Invoke(progressMessage, done, total);
        }

        _logger.LogInformation(
            "ModelComparer: прочитано {Count} элементов модели «{Title}».",
            snapshots.Count,
            ReadTitle(document));

        return snapshots;
    }

    /// <summary>
    ///     The ids of the categories the comparison reads: every model category of the document
    ///     except the built-in noise categories.
    /// </summary>
    private static List<ElementId> ResolveModelCategoryIds(Document document)
    {
        var noiseIds = NoiseCategories.Ids(document);

        return document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .Where(id => !noiseIds.Contains(id))
            .ToList();
    }

    /// <summary>
    ///     The type of a link instance: the type element is the link identity in the document, because
    ///     every instance of one type shares the same linked document. An instance without a
    ///     resolvable type is skipped; a non-positive type id (R22/R23 report large ids as negative)
    ///     cannot address the type element and is skipped too.
    /// </summary>
    private bool TryReadLinkType(RevitLinkInstance instance, out ElementId typeId, out long typeValue)
    {
        typeId = ElementId.InvalidElementId;
        typeValue = 0;

        try
        {
            var readTypeId = instance.GetTypeId();
            if (readTypeId is null || readTypeId == ElementId.InvalidElementId) return false;

            var value = readTypeId.ToLong();
            if (value <= 0)
            {
                _logger.LogWarning(
                    "ModelComparer: тип экземпляра связи имеет неположительный Id {TypeId} (R22/R23 усекают большие Id) — экземпляр пропущен, связь в сводку не попала.",
                    value);
                return false;
            }

            typeId = readTypeId;
            typeValue = value;
            return true;
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "ModelComparer: тип экземпляра связи не прочитан — экземпляр пропущен.");
            return false;
        }
    }

    /// <summary>
    ///     The name of the link: the link type name (the «Имя связи» column of the «Управление
    ///     связями» dialog), the instance name as the fallback and a placeholder when neither is
    ///     readable. The name is the link identity between model versions, so an unreadable name must
    ///     still produce a non-empty one — an empty identity would pair the elements of the link with
    ///     the elements of the model.
    /// </summary>
    private string ReadLinkName(Document document, ElementId typeId, RevitLinkInstance instance)
    {
        try
        {
            var typeName = document.GetElement(typeId)?.Name;
            if (!string.IsNullOrWhiteSpace(typeName)) return typeName!.Trim();
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "ModelComparer: имя типа связи не прочитано — берётся имя экземпляра.");
        }

        try
        {
            var instanceName = instance.Name;
            if (!string.IsNullOrWhiteSpace(instanceName)) return instanceName.Trim();
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "ModelComparer: имя экземпляра связи не прочитано — берётся запасное имя.");
        }

        return FallbackLinkName;
    }

    /// <summary>
    ///     The linked document behind a link type, or <see langword="null" /> when the link is unloaded.
    ///     A link that reports itself loaded but hands out no document is treated as unloaded: its
    ///     elements cannot be read anyway, and the run summary must not claim it was read.
    /// </summary>
    private Document? ResolveLinkDocument(
        Document document,
        ElementId typeId,
        RevitLinkInstance instance,
        string sourceName)
    {
        try
        {
            if (!RevitLinkType.IsLoaded(document, typeId)) return null;

            var linkDocument = instance.GetLinkDocument();
            if (linkDocument is not null) return linkDocument;

            _logger.LogDebug(
                "ModelComparer: связь «{SourceName}» отмечена загруженной, но связанный документ недоступен — считается выгруженной.",
                sourceName);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                exception,
                "ModelComparer: состояние связи «{SourceName}» не прочитано — считается выгруженной.",
                sourceName);
        }

        return null;
    }

    /// <summary>
    ///     The link identity between model versions: the name trimmed and upper-cased, so a recased or
    ///     padded link name still pairs its elements; a renamed link gets a new identity.
    /// </summary>
    private static string SourceKeyOf(string name) => name.Trim().ToUpperInvariant();

    /// <summary>
    ///     The progress callback of one linked-model read: the step is named after the link and carries
    ///     the processed/total element counts of that link's document.
    /// </summary>
    private static Action<string, int, int>? LinkProgressReporter(
        Action<string, int, int>? progress,
        string sourceName)
    {
        if (progress is null) return null;

        var message = $"{LinkReadProgressPrefix} «{sourceName}»";
        return (_, done, total) => progress(message, done, total);
    }

    /// <summary>Logs the link summary of one compared document.</summary>
    private void LogLinksSummary(Document document, IReadOnlyList<LinkSnapshotInfo> links, int linkElementCount)
    {
        var loadedCount = 0;
        foreach (var link in links)
        {
            if (link.IsLoaded) loadedCount++;
        }

        _logger.LogInformation(
            "ModelComparer: связи модели «{Title}» — загруженных: {LoadedLinks}, выгруженных: {UnloadedLinks}, элементов из связей: {LinkElementCount}.",
            ReadTitle(document),
            loadedCount,
            links.Count - loadedCount,
            linkElementCount);
    }

    /// <summary>
    ///     Reads one element. Every field is read in its own guarded helper; the outer guard keeps a
    ///     failure that no single field read expects from failing the run. The source identity of the
    ///     document is stamped on the snapshot, so an element of a linked model keeps it even when no
    ///     field of the element could be read.
    /// </summary>
    private ElementSnapshot ReadSnapshot(
        Document document,
        Element element,
        string parameterName,
        Dictionary<long, TypeData> typeCache,
        string? sourceKey,
        string? sourceName,
        bool includeGeometry)
    {
        var geometry = ReadGeometry(element, includeGeometry);

        try
        {
            var type = ResolveType(document, element, parameterName, typeCache);

            return new ElementSnapshot(
                ReadElementId(element),
                ReadUniqueId(element),
                ReadCategoryName(element),
                type.FamilyName,
                type.TypeName,
                ReadName(element),
                ReadLevelName(document, element),
                ReadCode(element, type, parameterName),
                isRoom: element is Room,
                sourceKey: sourceKey,
                sourceName: sourceName,
                geometry: geometry);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                exception,
                "ModelComparer: элемент {ElementId} не прочитан — его поля пусты.",
                ReadElementId(element));

            return EmptySnapshot(element, sourceKey, sourceName, geometry);
        }
    }

    /// <summary>
    ///     Reads the geometry fingerprint when the run includes geometry; a failure is already logged by
    ///     the geometry reader and degrades to «нет данных», never to a failed run.
    /// </summary>
    private ElementGeometry? ReadGeometry(Element element, bool includeGeometry)
    {
        if (!includeGeometry) return null;

        try
        {
            return _geometryReader.Read(element);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                exception,
                "ModelComparer: геометрия элемента {ElementId} не прочитана — элемент не участвует в проверке геометрии.",
                ReadElementId(element));

            return null;
        }
    }

    /// <summary>
    ///     The snapshot of an element no field of which could be read: only the identity is kept, so
    ///     the element still takes part in the comparison.
    /// </summary>
    private ElementSnapshot EmptySnapshot(
        Element element,
        string? sourceKey,
        string? sourceName,
        ElementGeometry? geometry) => new(
        ReadElementId(element),
        ReadUniqueId(element),
        string.Empty,
        string.Empty,
        string.Empty,
        ReadName(element),
        string.Empty,
        classificationCode: null,
        isRoom: element is Room,
        sourceKey: sourceKey,
        sourceName: sourceName,
        geometry: geometry);

    /// <summary>
    ///     The type data of the element: an element without a type, an in-place family (its type id is
    ///     its own id) and a type that cannot be resolved all get empty data.
    /// </summary>
    private TypeData ResolveType(
        Document document,
        Element element,
        string parameterName,
        Dictionary<long, TypeData> cache)
    {
        ElementId typeId;
        try
        {
            typeId = element.GetTypeId();
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "тип", element);
            return TypeData.Empty;
        }

        if (typeId is null || typeId == ElementId.InvalidElementId) return TypeData.Empty;

        var key = typeId.ToLong();
        if (cache.TryGetValue(key, out var cached)) return cached;

        var type = ReadTypeData(document, element, typeId, parameterName);
        cache[key] = type;
        return type;
    }

    /// <summary>
    ///     Reads the family name, the type name and the type-level code once per type.
    /// </summary>
    private TypeData ReadTypeData(
        Document document,
        Element element,
        ElementId typeId,
        string parameterName)
    {
        try
        {
            var typeElement = typeId.ToElementOrDefault(document);
            if (typeElement is null || typeElement.Id == element.Id) return TypeData.Empty;

            var typeName = typeElement.Name ?? string.Empty;
            return new TypeData(
                ReadFamilyName(typeElement, typeName),
                typeName,
                ReadTextParameter(typeElement, parameterName));
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "данные типа", element);
            return TypeData.Empty;
        }
    }

    /// <summary>
    ///     The family the element is reported under: the family of a family symbol, the type name for
    ///     a system family type — a system type has no family of its own, and it is the type that
    ///     identifies the element in the report.
    /// </summary>
    private static string ReadFamilyName(Element typeElement, string typeName)
    {
        if (typeElement is not FamilySymbol symbol) return typeName;

        var familyName = symbol.FamilyName;
        return string.IsNullOrWhiteSpace(familyName) ? typeName : familyName;
    }

    /// <summary>
    ///     The classification code of one element: the type-level code first, the same-named instance
    ///     parameter as the fallback. Only a text parameter carries a code; the value is trimmed, an
    ///     empty value means the code is not filled.
    /// </summary>
    private string ReadCode(Element element, TypeData type, string parameterName)
    {
        if (parameterName.Length == 0) return string.Empty;
        if (type.Code.Length > 0) return type.Code;

        return ReadTextParameter(element, parameterName);
    }

    /// <summary>
    ///     Reads one text parameter of an element. A missing parameter, a parameter of another storage
    ///     type and a parameter without a value all read as an empty string.
    /// </summary>
    private string ReadTextParameter(Element element, string parameterName)
    {
        if (parameterName.Length == 0) return string.Empty;

        try
        {
            var parameter = element.FindParameter(parameterName);
            if (parameter is null || parameter.StorageType != StorageType.String) return string.Empty;

            return parameter.AsString()?.Trim() ?? string.Empty;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, $"параметр «{parameterName}»", element);
            return string.Empty;
        }
    }

    /// <summary>The document-local element id; <c>0</c> when the id cannot be read.</summary>
    private static long ReadElementId(Element element)
    {
        try
        {
            return element.Id.ToLong();
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>
    ///     The unique id: the comparison key that survives reopening and saving the document. Revit
    ///     guarantees it for a live element; an unreadable one leaves the element unmatched.
    /// </summary>
    private string ReadUniqueId(Element element)
    {
        try
        {
            return element.UniqueId ?? string.Empty;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "уникальный Id", element);
            return string.Empty;
        }
    }

    /// <summary>The category name the dashboard groups the rows by.</summary>
    private string ReadCategoryName(Element element)
    {
        try
        {
            return element.Category?.Name ?? string.Empty;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "категорию", element);
            return string.Empty;
        }
    }

    /// <summary>The element name as <see cref="Element.Name" /> reports it.</summary>
    private string ReadName(Element element)
    {
        try
        {
            return element.Name ?? string.Empty;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "имя", element);
            return string.Empty;
        }
    }

    /// <summary>
    ///     The name of the level the element sits on. An element with no level association (or a
    ///     level that is no longer resolvable) reads as an empty name.
    /// </summary>
    private string ReadLevelName(Document document, Element element)
    {
        try
        {
            var levelId = element.LevelId;
            if (levelId is null || levelId == ElementId.InvalidElementId) return string.Empty;

            return levelId.ToElementOrDefault<Level>(document)?.Name ?? string.Empty;
        }
        catch (Exception exception)
        {
            LogReadFailure(exception, "уровень", element);
            return string.Empty;
        }
    }

    /// <summary>The phase message of the progress window: the document whose elements are being read.</summary>
    private static string ProgressMessage(Document document)
    {
        var title = ReadTitle(document);
        return title.Length == 0 ? "Чтение элементов" : $"Чтение элементов «{title}»";
    }

    /// <summary>The document title; an unreadable title reads as an empty string.</summary>
    private static string ReadTitle(Document document)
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

    private void LogReadFailure(Exception exception, string field, Element element) =>
        _logger.LogDebug(
            exception,
            "ModelComparer: не удалось прочитать {Field} элемента {ElementId}.",
            field,
            ReadElementId(element));

    /// <summary>The type-level data shared by every instance of one element type.</summary>
    private sealed class TypeData
    {
        public static readonly TypeData Empty = new(string.Empty, string.Empty, string.Empty);

        public TypeData(string familyName, string typeName, string code)
        {
            FamilyName = familyName;
            TypeName = typeName;
            Code = code;
        }

        public string FamilyName { get; }
        public string TypeName { get; }
        public string Code { get; }
    }
}
