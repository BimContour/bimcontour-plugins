using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using BimContour.Revit.ModelComparer.Core.Parameters;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer.Services;

/// <summary>
///     Reads the required parameter values of the matched elements for the «Параметры» tab. The
///     target document is resolved by <see cref="DocumentIdentity.Key" /> among the open documents
///     and is never activated: element ids are document-local and the active model must not change.
///     Read-only: no transaction is opened and the model is never written. Runs on the Revit thread.
///     The read is best-effort: a non-positive id, an id the running Revit version cannot address, a
///     deleted element and an unreadable parameter degrade the values instead of failing the read.
/// </summary>
public sealed class ModelParameterReader
{
    private const string NoDocumentKeyMessage =
        "Модель для чтения параметров не определена — выполните сравнение заново.";

    private const string DocumentNotFoundMessage =
        "Модель не найдена среди открытых документов — возможно, она закрыта. Обновите список моделей и выполните сравнение заново.";

    private readonly ILogger<ModelParameterReader> _logger;

    /// <summary>Creates the parameter reader.</summary>
    /// <param name="logger">The logger of skipped elements and unreadable parameters.</param>
    public ModelParameterReader(ILogger<ModelParameterReader> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Reads the given parameters of the given elements of one open document. Only the elements
    ///     that still exist come back: non-positive ids, ids above the addressable range of the
    ///     running Revit version (R22/R23 carry ids as int32) and ids of deleted elements are
    ///     skipped, because the model may have changed since the comparison. A parameter that the
    ///     element and its type lack, and a parameter without a value, read as an empty string.
    /// </summary>
    /// <param name="uiApplication">The UI application whose open documents are searched.</param>
    /// <param name="documentKey">The <see cref="DocumentIdentity.Key" /> of the model to read.</param>
    /// <param name="elementIds">The element ids to read; ids are document-local.</param>
    /// <param name="parameterNames">The parameter names to read, by name with a fallback to the type.</param>
    /// <returns>The values by element id; an element that could not be read has no entry.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">
    ///     The document key is empty or the document is not open.
    /// </exception>
    public IReadOnlyDictionary<long, ElementParameterValues> Read(
        UIApplication uiApplication,
        string documentKey,
        IReadOnlyList<long> elementIds,
        IReadOnlyList<string> parameterNames)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (documentKey is null) throw new ArgumentNullException(nameof(documentKey));
        if (elementIds is null) throw new ArgumentNullException(nameof(elementIds));
        if (parameterNames is null) throw new ArgumentNullException(nameof(parameterNames));

        if (string.IsNullOrWhiteSpace(documentKey)) throw new InvalidOperationException(NoDocumentKeyMessage);

        var document = FindDocument(uiApplication, documentKey);
        if (document is null) throw new InvalidOperationException(DocumentNotFoundMessage);

        var names = ResolveNames(parameterNames);
        var values = new Dictionary<long, ElementParameterValues>(elementIds.Count);

        foreach (var elementId in elementIds)
        {
            if (values.ContainsKey(elementId)) continue;

            var elementValues = ReadElement(document, elementId, names);
            if (elementValues is not null) values[elementId] = elementValues;
        }

        _logger.LogInformation(
            "ModelComparer: параметры {Count} элементов модели «{Title}» прочитаны по {ParameterCount} именам.",
            values.Count,
            ReadTitle(document),
            names.Count);

        return values;
    }

    /// <summary>
    ///     Reads the areas of the given rooms of one open document, in square metres. The target
    ///     document is resolved by <see cref="DocumentIdentity.Key" /> and is never activated; rooms
    ///     that do not exist, non-positive ids and ids the running Revit version cannot address are
    ///     skipped. The area is the built-in <c>ROOM_AREA</c> parameter converted from the internal
    ///     square feet to square metres. Runs on the Revit thread; read-only.
    /// </summary>
    /// <param name="uiApplication">The UI application whose open documents are searched.</param>
    /// <param name="documentKey">The <see cref="DocumentIdentity.Key" /> of the model to read.</param>
    /// <param name="elementIds">The room element ids to read; ids are document-local.</param>
    /// <returns>The area in square metres by element id; a room without a readable area has no entry.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">
    ///     The document key is empty or the document is not open.
    /// </exception>
    public IReadOnlyDictionary<long, double> ReadRoomAreas(
        UIApplication uiApplication,
        string documentKey,
        IReadOnlyList<long> elementIds)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (documentKey is null) throw new ArgumentNullException(nameof(documentKey));
        if (elementIds is null) throw new ArgumentNullException(nameof(elementIds));

        if (string.IsNullOrWhiteSpace(documentKey)) throw new InvalidOperationException(NoDocumentKeyMessage);

        var document = FindDocument(uiApplication, documentKey);
        if (document is null) throw new InvalidOperationException(DocumentNotFoundMessage);

        var areas = new Dictionary<long, double>(elementIds.Count);
        foreach (var elementId in elementIds)
        {
            if (elementId <= 0 || areas.ContainsKey(elementId)) continue;
            if (!TryCreateElementId(elementId, out var revitId)) continue;

            try
            {
                if (revitId.ToElementOrDefault(document) is not Room room) continue;

                var area = ReadAreaSquareMeters(room);
                if (area is not null) areas[elementId] = area.Value;
            }
            catch (Exception exception)
            {
                _logger.LogDebug(
                    exception,
                    "ModelComparer: площадь элемента {ElementId} не прочитана — элемент пропущен.",
                    elementId);
            }
        }

        _logger.LogInformation(
            "ModelComparer: площади {Count} помещений модели «{Title}» прочитаны.",
            areas.Count,
            ReadTitle(document));

        return areas;
    }

    /// <summary>
    ///     The area of one room in square metres: the built-in <c>ROOM_AREA</c> parameter, stored in
    ///     the internal square feet and converted for the report.
    /// </summary>
    private static double? ReadAreaSquareMeters(Room room)
    {
        var parameter = room.FindParameter(BuiltInParameter.ROOM_AREA);
        if (parameter is null || !parameter.HasValue) return null;

        return UnitUtils.ConvertFromInternalUnits(parameter.AsDouble(), UnitTypeId.SquareMeters);
    }

    /// <summary>
    ///     The parameter names worth a lookup: blank names are dropped, duplicates are read once.
    /// </summary>
    private static List<string> ResolveNames(IReadOnlyList<string> parameterNames)
    {
        return parameterNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    ///     Reads one element. A non-positive id, an id the running Revit version cannot address and a
    ///     deleted element read as no entry; a failure in any field read is logged and skips the
    ///     element, never the whole read.
    /// </summary>
    private ElementParameterValues? ReadElement(Document document, long elementId, List<string> names)
    {
        if (elementId <= 0) return null;
        if (!TryCreateElementId(elementId, out var revitId)) return null;

        try
        {
            var element = revitId.ToElementOrDefault(document);
            if (element is null) return null;

            var values = new Dictionary<string, string>(names.Count, StringComparer.Ordinal);
            foreach (var parameterName in names)
                values[parameterName] = ReadValue(element, parameterName.Trim());

            return new ElementParameterValues(elementId, values);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                exception,
                "ModelComparer: параметры элемента {ElementId} не прочитаны — элемент пропущен.",
                elementId);

            return null;
        }
    }

    /// <summary>
    ///     One parameter value. The instance is searched first, the element type is the fluent
    ///     fallback. A missing parameter and an unset value read as an empty string.
    /// </summary>
    private string ReadValue(Element element, string parameterName)
    {
        try
        {
            var parameter = element.FindParameter(parameterName);
            if (parameter is null || !parameter.HasValue) return string.Empty;

            var text = parameter.StorageType == StorageType.String
                ? parameter.AsString()
                : parameter.AsValueString();

            // An element-id parameter may render an empty display string; only the id is reliable.
            if (string.IsNullOrWhiteSpace(text) && parameter.StorageType == StorageType.ElementId)
                text = parameter.AsElementId().ToString();

            return text?.Trim() ?? string.Empty;
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                exception,
                "ModelComparer: параметр «{ParameterName}» не прочитан — значение пустое.",
                parameterName);

            return string.Empty;
        }
    }

    /// <summary>The open document with the given key; <see langword="null" /> when it is not open.</summary>
    private static Document? FindDocument(UIApplication uiApplication, string documentKey)
    {
        foreach (Document document in uiApplication.Application.Documents)
        {
            try
            {
                if (string.Equals(DocumentIdentity.Key(document), documentKey, StringComparison.Ordinal))
                    return document;
            }
            catch (Exception)
            {
                // A document that is closing no longer identifies itself; it cannot be the match.
            }
        }

        return null;
    }

    /// <summary>
    ///     Builds the Revit id for a positive <see cref="long" /> value. Revit 2022/2023 carry ids as
    ///     int32 only, so a larger value cannot be resolved there and is skipped instead of being
    ///     truncated into a different element.
    /// </summary>
    private static bool TryCreateElementId(long value, out ElementId elementId)
    {
#if REVIT2024_OR_GREATER
        elementId = new ElementId(value);
        return true;
#else
        if (value > int.MaxValue)
        {
            elementId = ElementId.InvalidElementId;
            return false;
        }

        elementId = new ElementId((int)value);
        return true;
#endif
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
}
