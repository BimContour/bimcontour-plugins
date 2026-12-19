using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.LinkedElementFinder.Core.Results;

namespace BimContour.Revit.LinkedElementFinder.Services.Abstractions;

/// <summary>
///     A search run described with plain data, so the view model can build it on the UI thread and run
///     it later on the Revit thread without touching the API from the UI.
/// </summary>
public sealed class LinkedSearchRequest
{
    /// <summary>Creates a search request.</summary>
    /// <param name="sourceKeys">The selected source keys (see <see cref="LinkSourceItem.Key" />).</param>
    /// <param name="elementIds">The distinct ids to look up, in the user's order.</param>
    public LinkedSearchRequest(IReadOnlyList<string> sourceKeys, IReadOnlyList<long> elementIds)
    {
        SourceKeys = sourceKeys;
        ElementIds = elementIds;
    }

    /// <summary>The selected source keys.</summary>
    public IReadOnlyList<string> SourceKeys { get; }

    /// <summary>The ids to look up.</summary>
    public IReadOnlyList<long> ElementIds { get; }
}

/// <summary>
///     Resolves element ids in the selected linked models (and optionally in the host document).
/// </summary>
public interface ILinkedElementSearchService
{
    /// <summary>
    ///     Looks <see cref="LinkedSearchRequest.ElementIds" /> up in every selected source. Produces one
    ///     row per found element and one <see cref="LinkedElementStatus.NotFound" /> row per id that no
    ///     selected loaded source contains. Runs on the Revit thread.
    /// </summary>
    IReadOnlyList<LinkedSearchRow> Search(Document hostDocument, LinkedSearchRequest request);
}
