using BimContour.Revit.WallByFace.Models;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Lists the choices the «Контур стен» tab is configured from: the model categories and parameter
///     names of its filter and the basic wall types the contour is built of. Everything is read
///     synchronously from the Revit thread and never changes the model.
/// </summary>
public sealed class ContourCatalogService
{
    private const int ParameterNameSampleLimit = 1500;

    private readonly DocumentCatalogService _catalog;

    /// <summary>Creates the contour catalog on top of the shared document catalog.</summary>
    /// <param name="catalog">The catalog of the plugin that lists the model categories of a document.</param>
    public ContourCatalogService(DocumentCatalogService catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    /// <summary>
    ///     Lists the model categories of the document as portable <c>BuiltInCategory</c> names with the
    ///     localized names for the UI, sorted by the displayed name — the same catalog the face filter of
    ///     the plugin offers.
    /// </summary>
    /// <param name="document">The document whose model categories are listed.</param>
    public IReadOnlyList<CategoryOption> ListCategories(Document document) => _catalog.ListCategories(document);

    /// <summary>
    ///     Lists the basic wall types of the document, sorted by name. The contour walls are built
    ///     with <c>Wall.Create</c>, which takes a basic wall type; stacked and curtain wall types have
    ///     no single thickness to offset by, so they are not offered.
    /// </summary>
    /// <param name="document">The document whose wall types are listed.</param>
    public IReadOnlyList<ContourWallTypeOption> ListWallTypes(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var options = new List<ContourWallTypeOption>();
        foreach (var wallType in document.CollectElements().OfClass<WallType>().ToElements().Cast<WallType>())
        {
            if (wallType.Kind != WallKind.Basic) continue;

            options.Add(new ContourWallTypeOption(
                ElementIdCompat.ToLong(wallType.Id),
                wallType.Name,
                GetThicknessMillimeters(wallType)));
        }

        return options.OrderBy(option => option.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     Lists the parameter names a filter rule may read: the pseudo parameters the plugin knows plus
    ///     the names of the parameters found on a sample of the selected categories' elements (instance
    ///     parameters and their type parameters), sorted for the editable combo box.
    /// </summary>
    /// <param name="document">The document the elements are read from.</param>
    /// <param name="categoryKeys">The portable <c>BuiltInCategory</c> keys of the selected categories.</param>
    public IReadOnlyList<string> ListParameterNames(Document document, IReadOnlyList<string> categoryKeys)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (categoryKeys is null) throw new ArgumentNullException(nameof(categoryKeys));

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ИД",
            "ИД типа",
            "Имя",
            "Категория"
        };

        var categories = ContourElementFilterCollector.ParseCategories(categoryKeys);
        if (categories.Count == 0) return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();

        var sampled = 0;
        var visitedTypeIds = new HashSet<ElementId>();
        foreach (var element in document.CollectElements().OfCategories(categories.ToArray()).Instances().ToElements())
        {
            if (sampled++ >= ParameterNameSampleLimit) break;

            CollectNames(element, names);

            var typeId = element.GetTypeId();
            if (typeId is null || typeId == ElementId.InvalidElementId || !visitedTypeIds.Add(typeId)) continue;
            if (typeId.ToElementOrDefault<Element>(document) is { } type) CollectNames(type, names);
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     Finds the wall type the settings refer to; <see langword="null" /> when the id is gone or is
    ///     not a basic wall type.
    /// </summary>
    /// <param name="document">The document to resolve the type in.</param>
    /// <param name="id">The stored wall type id.</param>
    public ContourWallTypeOption? FindWallType(Document document, long id)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var wallType = ResolveWallType(document, id);
        return wallType is null
            ? null
            : new ContourWallTypeOption(id, wallType.Name, GetThicknessMillimeters(wallType));
    }

    /// <summary>The total thickness of a wall type in millimetres; zero when it cannot be read.</summary>
    /// <param name="wallType">The wall type whose thickness is read.</param>
    public static double GetThicknessMillimeters(WallType wallType)
    {
        if (wallType is null) throw new ArgumentNullException(nameof(wallType));

        return ReadThicknessFeet(wallType).ToMillimeters();
    }

    /// <summary>
    ///     The total thickness of a wall type in feet: the type width, or the width of the compound
    ///     structure layers when the type width is not readable. Zero is returned when neither works.
    /// </summary>
    internal static double ReadThicknessFeet(WallType wallType)
    {
        if (wallType is null) throw new ArgumentNullException(nameof(wallType));

        try
        {
            var width = wallType.Width;
            if (width > 0) return width;
        }
        catch (Exception)
        {
            // A type whose width is not readable falls back to its compound structure.
        }

        try
        {
            var compoundStructure = wallType.GetCompoundStructure();
            if (compoundStructure is not null)
            {
                var width = compoundStructure.GetWidth();
                if (width > 0) return width;
            }
        }
        catch (Exception)
        {
            // A type without a readable compound structure has no thickness at all.
        }

        return 0;
    }

    /// <summary>Resolves a basic wall type by its stored id; <see langword="null" /> when it is not resolvable.</summary>
    internal static WallType? ResolveWallType(Document document, long id)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (!ElementIdCompat.TryCreate(id, out var elementId) || elementId is null) return null;

        var wallType = elementId.ToElementOrDefault<WallType>(document);
        return wallType is { Kind: WallKind.Basic } ? wallType : null;
    }

    private static void CollectNames(Element element, HashSet<string> names)
    {
        foreach (var parameter in element.GetOrderedParameters())
        {
            var name = parameter.Definition?.Name;
            if (string.IsNullOrWhiteSpace(name)) continue;
            names.Add(name!);
        }
    }
}
