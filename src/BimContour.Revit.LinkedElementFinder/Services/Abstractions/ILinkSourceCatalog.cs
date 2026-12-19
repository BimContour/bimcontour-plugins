using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.LinkedElementFinder.Services.Abstractions;

/// <summary>
///     Lists the models the plugin can search and loads an unloaded link on demand.
/// </summary>
public interface ILinkSourceCatalog
{
    /// <summary>
    ///     Returns the host document and every linked Revit model of <paramref name="document" />, with
    ///     their loaded state. Runs on the Revit thread.
    /// </summary>
    IReadOnlyList<LinkSourceItem> GetSources(Document document);

    /// <summary>
    ///     Loads the link behind <paramref name="sourceKey" />. Returns <see langword="false" /> and the
    ///     reason in <paramref name="error" /> when Revit could not load it (missing file, unloaded
    ///     workset, a failure the suppression did not cover).
    /// </summary>
    bool TryLoad(Document document, string sourceKey, out string? error);
}
