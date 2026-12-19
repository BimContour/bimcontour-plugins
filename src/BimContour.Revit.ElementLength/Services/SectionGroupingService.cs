using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.ElementLength.Core.Definitions;
using BimContour.Revit.ElementLength.Core.Sections;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementLength.Services;

/// <summary>
///     The outcome of one grouping run: the section groups ordered by size, the representative type
///     name of every member element and the counters of the run.
/// </summary>
public sealed class SectionGroupingRun
{
    public SectionGroupingRun(
        IReadOnlyList<SectionGroup> groups,
        IReadOnlyDictionary<long, string> typeNamesByElementId,
        int elementCount,
        int noGeometryCount)
    {
        Groups = groups ?? throw new ArgumentNullException(nameof(groups));
        TypeNamesByElementId = typeNamesByElementId ?? throw new ArgumentNullException(nameof(typeNamesByElementId));
        ElementCount = elementCount;
        NoGeometryCount = noGeometryCount;
    }

    public IReadOnlyList<SectionGroup> Groups { get; }

    /// <summary>The representative type name per member element id.</summary>
    public IReadOnlyDictionary<long, string> TypeNamesByElementId { get; }

    /// <summary>The number of candidate elements the run processed.</summary>
    public int ElementCount { get; }

    /// <summary>The number of elements skipped: no readable geometry or a degenerate section.</summary>
    public int NoGeometryCount { get; }
}

/// <summary>
///     Runs the grouping: extracts the geometry of every candidate element on the Revit thread, then
///     computes the PCA axes, the section signature and the tolerance key in the Core domain, and
///     returns the resulting groups. Pure read of the model — no transaction.
/// </summary>
public sealed class SectionGroupingService
{
    private readonly ElementGeometryService _geometry;
    private readonly ILogger<SectionGroupingService> _logger;

    public SectionGroupingService(ElementGeometryService geometry, ILogger<SectionGroupingService> logger)
    {
        _geometry = geometry;
        _logger = logger;
    }

    /// <summary>Groups the candidate elements of <paramref name="settings" /> by section geometry.</summary>
    public SectionGroupingRun Run(
        Document document,
        ElementLengthSettings settings,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var candidates = _geometry.ResolveCandidates(
            document,
            settings.IncludedCategoryIds);

        var signatures = new List<SectionSignature>(candidates.Count);
        var typeNamesByElementId = new Dictionary<long, string>();
        var noGeometryCount = 0;
        var processed = 0;

        foreach (var element in candidates)
        {
            processed++;
            try
            {
                var geometry = _geometry.Extract(element);
                var signature = geometry is null
                    ? null
                    : SectionSignature.From(geometry.ElementId, geometry.Points, geometry.VolumeMm3);

                if (signature is null)
                {
                    noGeometryCount++;
                }
                else
                {
                    signatures.Add(signature);
                    typeNamesByElementId[geometry!.ElementId] = geometry.TypeName;
                }
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "ElementLength: геометрия элемента {ElementId} не прочитана.", element.Id.ToLong());
                noGeometryCount++;
            }

            progress?.Invoke(new ProgressReport($"Геометрия — {processed}/{candidates.Count}", processed, candidates.Count));
        }

        return new SectionGroupingRun(
            SectionGrouper.Group(signatures),
            typeNamesByElementId,
            candidates.Count,
            noGeometryCount);
    }
}
