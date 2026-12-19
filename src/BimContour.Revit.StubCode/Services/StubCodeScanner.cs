using BimContour.Revit.StubCode.Core.Definitions;
using BimContour.Revit.StubCode.Core.Scanning;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.StubCode.Services;

/// <summary>
///     Scans the document for the elements that need the stub code. Every non-type element is looked
///     at; it gets the code when it cannot be shown in a 3D view — it is view-specific or has no
///     bounding box in model coordinates — and the verdict itself belongs to
///     <see cref="EmptyElementRule" />. The type read (parameter presence, current code) is cached per
///     type id, so a model with many instances of one type resolves the type and its parameter once.
///     The bounding box is the only geometry call on purpose: walking
///     <see cref="GeometryInstance.GetInstanceGeometry" /> on a broken instance hangs Revit (an empty
///     curtain-wall panel does exactly that), while a null box already means «nothing to navigate
///     to». A single unreadable element is logged and counted, never thrown.
/// </summary>
public sealed class StubCodeScanner : IStubCodeScanner
{
    /// <summary>How often the scan reports its progress: the progress window is redrawn on each report.</summary>
    private const int ProgressStep = 200;

    private readonly ILogger<StubCodeScanner> _logger;

    public StubCodeScanner(ILogger<StubCodeScanner> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public StubScanResult Scan(
        Document document,
        string parameterName,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var elements = document.CollectElements().WhereElementIsNotElementType().ToElements();
        var total = elements.Count;

        // An empty parameter name is a configuration error, not a scan failure: no element can carry
        // such a parameter, so every element is reported as «без параметра» instead of thrown.
        if (string.IsNullOrWhiteSpace(parameterName))
        {
            progress?.Invoke(new ProgressReport(ProgressText(total, total), total, total));
            return new StubScanResult(Array.Empty<StubCandidate>(), total, 0, total, 0);
        }

        var candidates = new List<StubCandidate>();
        var types = new Dictionary<long, TypeInfo?>();
        var withoutType = 0;
        var withoutParameter = 0;
        var unreadable = 0;
        var done = 0;

        foreach (var element in elements)
        {
            done++;
            if (done % ProgressStep == 0)
                progress?.Invoke(new ProgressReport(ProgressText(done, total), done, total));

            try
            {
                var typeId = element.GetTypeId();
                if (typeId is null || typeId == ElementId.InvalidElementId)
                {
                    withoutType++;
                    continue;
                }

                // On Revit 2022/2023 the API exposes ids as int32, and Nice3point ToLong() turns an id
                // above int32.MaxValue into a negative number. Such an id must not be dereferenced
                // (GetElement throws for it) — the element is treated as having no readable type.
                var typeKey = typeId.ToLong();
                if (typeKey <= 0)
                {
                    withoutType++;
                    continue;
                }

                if (!types.TryGetValue(typeKey, out var typeInfo))
                {
                    typeInfo = ReadTypeInfo(document, typeId, parameterName);
                    types[typeKey] = typeInfo;
                }

                if (typeInfo is null)
                {
                    withoutParameter++;
                    continue;
                }

                var reason = ResolveEmptyReason(element);
                if (reason is null) continue;

                candidates.Add(new StubCandidate(
                    element.Id.ToLong(),
                    typeKey,
                    element.Category?.Name ?? string.Empty,
                    ReadFamilyName(element),
                    typeInfo.Name,
                    element.Name,
                    reason.Value,
                    typeInfo.CurrentCode,
                    typeInfo.IsWritable));
            }
            catch (Exception exception)
            {
                // A geometry read throws for some elements and families; such an element is counted
                // as unreadable instead of stopping the pass.
                unreadable++;
                _logger.LogWarning(exception, "StubCode: элемент {ElementId} не прочитан.", element.Id.ToLong());
            }
        }

        progress?.Invoke(new ProgressReport(ProgressText(done, total), done, total));

        return new StubScanResult(candidates, total, withoutType, withoutParameter, unreadable);
    }

    /// <summary>
    ///     Reads the type once: its name, the current code and whether the stub can be written into
    ///     the type's parameter. A missing type, a missing parameter or a parameter of another storage
    ///     type means the type cannot carry the stub, and its instances are counted as «без
    ///     параметра». A read-only parameter still yields candidates with <c>IsWritable = false</c>:
    ///     the plan reports them as «Только чтение» instead of silently dropping them.
    /// </summary>
    private static TypeInfo? ReadTypeInfo(Document document, ElementId typeId, string parameterName)
    {
        try
        {
            var type = typeId.ToElementOrDefault<ElementType>(document);
            if (type is null) return null;

            var parameter = type.FindParameter(parameterName);
            if (parameter is null || parameter.StorageType != StorageType.String) return null;

            return new TypeInfo(type.Name, parameter.AsString()?.Trim(), !parameter.IsReadOnly);
        }
        catch (Exception)
        {
            // An unreadable type is treated as a type without the parameter; the pass keeps going.
            return null;
        }
    }

    /// <summary>
    ///     Applies the 3D-visibility rule to one element. A view-specific element exists only in its
    ///     owner 2D view, so a 3D view has nothing to show. A model element without a bounding box has
    ///     no extents to frame, so «Show Elements» and zoom cannot navigate to it — an empty
    ///     curtain-wall panel behaves exactly like that. The box is deliberately the only geometry
    ///     call: walking <see cref="GeometryInstance.GetInstanceGeometry" /> on such an element hangs
    ///     Revit, and a null box already gives the same verdict.
    /// </summary>
    private EmptyElementReason? ResolveEmptyReason(Element element)
    {
        var hasModelBoundingBox = false;
        if (!element.ViewSpecific)
        {
            try
            {
                hasModelBoundingBox = element.get_BoundingBox(null) is not null;
            }
            catch (Exception exception)
            {
                // A box that cannot be read is a box Revit cannot navigate to.
                _logger.LogWarning(
                    exception,
                    "StubCode: габариты элемента {ElementId} не прочитаны — элемент считается невидимым в 3D.",
                    element.Id.ToLong());
            }
        }

        return EmptyElementRule.Evaluate(element.ViewSpecific, hasModelBoundingBox);
    }

    /// <summary>
    ///     The family name the results table shows: only a <see cref="FamilyInstance" /> has one, every
    ///     other element reports an empty family cell.
    /// </summary>
    private static string ReadFamilyName(Element element) =>
        element is FamilyInstance instance
            ? instance.Symbol?.Family?.Name ?? string.Empty
            : string.Empty;

    private static string ProgressText(int done, int total) => $"Поиск невидимых в 3D элементов: {done} из {total}";

    /// <summary>One distinct element type: the name shown by the table, its current code and whether the stub can be written.</summary>
    private sealed class TypeInfo
    {
        public TypeInfo(string name, string? currentCode, bool isWritable)
        {
            Name = name;
            CurrentCode = currentCode;
            IsWritable = isWritable;
        }

        public string Name { get; }

        public string? CurrentCode { get; }

        public bool IsWritable { get; }
    }
}
