namespace BimContour.Revit.ModelComparer.Services;

/// <summary>
///     The built-in noise categories the comparison never reads: linked files, grids, levels and
///     imported objects (DWG/IFC). The same exclusions the ParameterValidator candidate set uses.
/// </summary>
internal static class NoiseCategories
{
    private static readonly BuiltInCategory[] BuiltInCategories =
    [
        BuiltInCategory.OST_RvtLinks,
        BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_Levels,
        BuiltInCategory.OST_ImportObjectStyles
    ];

    /// <summary>The document ids of the noise categories; a category absent from the document is skipped.</summary>
    /// <param name="document">The document whose categories are resolved.</param>
    public static HashSet<ElementId> Ids(Document document)
    {
        return new HashSet<ElementId>(BuiltInCategories
            .Select(builtInCategory => builtInCategory.ToCategory(document))
            .Where(category => category is not null)
            .Select(category => category!.Id));
    }
}
