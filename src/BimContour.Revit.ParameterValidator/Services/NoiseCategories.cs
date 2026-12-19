using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.ParameterValidator.Services;

/// <summary>
///     The built-in noise categories the validation never touches: linked files, grids, levels and
///     imported objects (DWG/IFC). Shared by the candidate collection and the settings tab, which
///     does not offer them as exclusions — checking them would change nothing. The same exclusions
///     the SectionParameter candidate set uses.
/// </summary>
internal static class NoiseCategories
{
    private static readonly BuiltInCategory[] BuiltInCategories =
    {
        BuiltInCategory.OST_RvtLinks,
        BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_Levels,
        BuiltInCategory.OST_ImportObjectStyles
    };

    /// <summary>The document ids of the noise categories; a category absent from the document is skipped.</summary>
    public static HashSet<ElementId> Ids(Document document)
    {
        return new HashSet<ElementId>(BuiltInCategories
            .Select(builtInCategory => builtInCategory.ToCategory(document))
            .Where(category => category is not null)
            .Select(category => category!.Id));
    }
}
