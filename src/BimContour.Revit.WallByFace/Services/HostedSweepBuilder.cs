using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Core.Targets;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     The profile engine: for every source element it creates a hosted profile of the chosen category —
///     «Выступающий профиль» (<c>NewFascia</c>), «Желоб» (<c>NewGutter</c>) or «Краевой выступ»
///     (<c>NewSlabEdge</c>) — along the element edges the <see cref="EdgeRule" /> selects. The selected
///     edges are grouped into chains (see <see cref="EdgeChainBuilder" />) and one profile element is
///     created per chain from a single <see cref="ReferenceArray" />, so the segments join at the
///     corners; a chain Revit rejects falls back to one edge per creation.
/// </summary>
/// <remarks>
///     <para>
///         A hosted profile lives on its host element and dies with it, so the host has to be a roof
///         (<see cref="RoofBase" />) for a fascia and a gutter, and a floor (<see cref="Floor" />) for a
///         slab edge; anything else is reported as skipped with the reason. The source elements are
///         never deleted in this mode.
///     </para>
///     <para>
///         A <c>Solid</c>, an <c>Edge</c> and its <c>Reference</c> are invalidated by the next document
///         regeneration — by the next element's commit — so the edges are re-read for every creation and
///         matched to the selection by the quantized endpoint signature. One element is one transaction:
///         a failure of one element keeps the profiles of the others.
///     </para>
///     <para>
///         Re-running the plugin does not duplicate profiles: the hosted sweeps already living on the
///         element are read through <see cref="Element.GetDependentElements" /> and an edge that already
///         carries a segment of such a sweep is excluded (<c>HostedSweep.get_ReferenceCurve</c> returns
///         the curve only for a covered edge). A second run adds the edges that are still free.
///     </para>
///     <para>
///         A chain Revit rejects as one array is built incrementally instead: the chain is walked edge
///         by edge, the first accepted edge starts a profile element and every following adjacent edge is
///         appended with <c>HostedSweep.AddSegment</c>, so the accepted segments of the chain stay one
///         element. A rejected edge is skipped and the walk continues from the last accepted edge; if the
///         walk is broken, the next accepted edge starts a new profile element.
///     </para>
/// </remarks>
public sealed class HostedSweepBuilder
{
    /// <summary>One metre in feet: Revit geometry is in feet, the row total is reported in metres.</summary>
    private const double FeetToMeters = 0.3048;

    private readonly ProgressWindowService _progress;
    private readonly ILogger<HostedSweepBuilder> _logger;

    /// <summary>
    ///     The occupancy marks of the run: the path curve signatures already covered by a profile of the
    ///     target category. Read once per run and extended as the run creates profiles, so the next
    ///     element does not duplicate a coincident path either.
    /// </summary>
    private HashSet<string>? _occupiedSignatures;

    /// <summary>Creates the profile engine.</summary>
    /// <param name="progress">The progress window shown while the profiles are built.</param>
    /// <param name="logger">The plugin log.</param>
    public HostedSweepBuilder(ProgressWindowService progress, ILogger<HostedSweepBuilder> logger)
    {
        _progress = progress;
        _logger = logger;
    }

    /// <summary>
    ///     Builds the profiles of the collected elements and returns the result rows. The rows are
    ///     already filled with the element metadata; this method sets the statuses, the created ids, the
    ///     total edge length and the messages. All profiles of the run are created inside the single run
    ///     transaction, so the model receives them in one step; a failure of one element is reported in
    ///     its row and keeps the profiles of the others. Must be called on the Revit thread.
    /// </summary>
    /// <param name="document">The document to build in.</param>
    /// <param name="sources">The collected elements, already read on the Revit thread.</param>
    /// <param name="rows">The result rows, one per collected element, in the filter order.</param>
    /// <param name="target">The profile category to create.</param>
    /// <param name="profileType">The document type of the profile category.</param>
    /// <param name="rule">The edge rule: bottom edges or the whole contour.</param>
    internal IReadOnlyList<BuildRow> Build(
        Document document,
        IReadOnlyList<SourceElementInfo> sources,
        IReadOnlyList<BuildRow> rows,
        TargetKind target,
        ElementType profileType,
        EdgeRule rule)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (rows is null) throw new ArgumentNullException(nameof(rows));
        if (profileType is null) throw new ArgumentNullException(nameof(profileType));
        if (rule is null) throw new ArgumentNullException(nameof(rule));

        try
        {
            _occupiedSignatures = ProfileHostMarks.ReadOccupiedSignatures(document, target);

            var processed = 0;
            foreach (var source in sources)
            {
                processed++;
                _progress.Report(
                    "Элемент " + processed + " из " + sources.Count + ": " + source.Name,
                    processed,
                    sources.Count);

                var row = rows.FirstOrDefault(candidate => candidate.ElementId == source.ElementId);
                if (row is null || row.Status == BuildStatus.Skipped) continue;

                try
                {
                    BuildElement(document, source.Element, row, target, profileType, rule);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "WallByFace: profiles of element {ElementId} were not built.", source.ElementId);
                    row.Status = BuildStatus.Error;
                    row.Message = exception.Message;
                }
            }

            return rows;
        }
        finally
        {
            _occupiedSignatures = null;
        }
    }

    /// <summary>
    ///     Builds the profiles of one element in a single transaction: the host is validated, the edges
    ///     the existing profiles already cover are excluded, the rest are grouped into chains and one
    ///     profile element is created per chain.
    /// </summary>
    private void BuildElement(
        Document document,
        Element element,
        BuildRow row,
        TargetKind target,
        ElementType profileType,
        EdgeRule rule)
    {
        if (!IsHostSupported(element, target))
        {
            // A railing has no solid body (its visible lamella is generated from the railing type), so it
            // cannot be the host of a hosted sweep itself. Its path is rebuilt with helper model lines and
            // the profile is created on those lines; every other element is reported as a wrong host.
            if (element is Railing railing)
            {
                BuildRailingProfiles(document, railing, row, target, profileType, rule);
                return;
            }

            row.Status = BuildStatus.Skipped;
            row.Message = HostMismatchMessage(target);
            return;
        }

        IReadOnlyList<ElementEdge> edges;
        double? minimumZ;
        try
        {
            edges = EdgeReader.ReadEdges(element);
            minimumZ = ReadMinimumZ(element);
        }
        catch (Exception exception)
        {
            // One element with unreadable geometry must not fail the whole run.
            _logger.LogWarning(exception, "WallByFace: не удалось прочитать кромки элемента {ElementId}.", row.ElementId);
            row.Status = BuildStatus.Skipped;
            row.Message = "Геометрия элемента недоступна";
            return;
        }

        var selected = new List<ElementEdge>();
        foreach (var edge in edges)
        {
            if (EdgeSelector.IsSelected(edge.ToCandidate(), rule, minimumZ)) selected.Add(edge);
        }

        if (selected.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = rule.Mode == EdgeMode.Bottom
                ? "Нет нижних кромок у элемента"
                : "Нет кромок, подходящих под правило";
            return;
        }

        // The edges that already carry a profile of this category: a repeated run adds the free edges
        // instead of duplicating the existing profiles.
        var occupied = ReadOccupiedSignatures(document, element, CategoryOf(target), edges);
        var free = new List<ElementEdge>(selected.Count);
        foreach (var edge in selected)
        {
            if (!occupied.Contains(edge.Signature)) free.Add(edge);
        }

        if (free.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "Все подходящие кромки уже заняты профилями ("
                          + selected.Count.ToString(CultureInfo.InvariantCulture) + ")";
            return;
        }

        var candidates = new List<EdgeCandidate>(free.Count);
        foreach (var edge in free) candidates.Add(edge.ToCandidate());

        var chains = EdgeChainBuilder.Build(candidates, rule.ToleranceMeters);

        var createdIds = new List<long>();
        var lengthMeters = 0.0;
        var coveredEdges = 0;
        string? firstError = null;

        foreach (var chain in chains)
        {
            var chainEdges = new List<ElementEdge>(chain.EdgeIndices.Count);
            foreach (var index in chain.EdgeIndices) chainEdges.Add(free[index]);

            var creation = CreateChainProfile(document, element, target, profileType, chainEdges, rule, firstError);
            firstError = creation.FirstError;
            createdIds.AddRange(creation.CreatedIds);
            lengthMeters += creation.LengthMeters;
            coveredEdges += creation.CoveredEdgeCount;
        }

        row.CreatedIds.AddRange(createdIds);
        row.LengthMeters = Math.Round(lengthMeters, 4);

        if (createdIds.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = firstError is { Length: > 0 } ? firstError : "Кромки не стали профилями";
            return;
        }

        row.Status = BuildStatus.Built;
        if (coveredEdges < free.Count)
        {
            row.Message = firstError is { Length: > 0 }
                ? "Не все кромки стали профилями: " + firstError
                : "Не все кромки стали профилями";
        }
    }

    /// <summary>
    ///     Creates the profile of one chain. The whole chain is tried first as one reference array — the
    ///     segments join at the shared corners, one profile element per contour. When Revit rejects the
    ///     chain, it is walked edge by edge instead: the first accepted edge starts a profile element and
    ///     the next adjacent edge is appended with <c>AddSegment</c>; a rejected edge is skipped and the
    ///     walk continues from the last accepted edge, so the accepted segments of the chain stay one
    ///     element. The geometry is re-read before every creation — a reference is valid only for the
    ///     read it came from.
    /// </summary>
    private ChainCreation CreateChainProfile(
        Document document,
        Element element,
        TargetKind target,
        ElementType profileType,
        IReadOnlyList<ElementEdge> chainEdges,
        EdgeRule rule,
        string? firstError)
    {
        var createdIds = new List<long>();
        var lengthMeters = 0.0;
        var covered = 0;

        // One read for the whole chain: it gives the references of the array attempt and, more
        // importantly, the adjacency of the incremental walk. The adjacency is plain indices, so it
        // survives the regeneration of the creations.
        var freshBySignature = ReadEdgesBySignature(element);
        var freshEdges = new ElementEdge?[chainEdges.Count];
        var present = new List<ElementEdge>(chainEdges.Count);
        for (var index = 0; index < chainEdges.Count; index++)
        {
            var match = freshBySignature.TryGetValue(chainEdges[index].Signature, out var fresh) ? fresh : null;
            freshEdges[index] = match;
            if (match is not null) present.Add(match);
        }

        var neighbours = BuildNeighbours(freshEdges, rule.ToleranceMeters / FeetToMeters);

        if (present.Count == chainEdges.Count)
        {
            try
            {
                var array = new ReferenceArray();
                foreach (var edge in present) array.Append(edge.Reference);

                var created = CreateHostedSweep(document, target, profileType, array);
                if (created is not null)
                {
                    createdIds.Add(ElementIdCompat.ToLong(created.Id));
                    foreach (var edge in chainEdges) lengthMeters += edge.LengthMeters;
                    return new ChainCreation(createdIds, lengthMeters, chainEdges.Count, firstError);
                }

                firstError ??= "Профиль не создан";
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException exception)
            {
                firstError ??= Describe(exception);
                _logger.LogWarning(exception, "WallByFace: a chain of edges did not become a profile.");
            }
        }

        // Incremental fallback: walk the chain in the order of its shared endpoints.
        var unused = new bool[chainEdges.Count];
        var remaining = 0;
        for (var index = 0; index < freshEdges.Length; index++)
        {
            if (freshEdges[index] is null) continue;

            unused[index] = true;
            remaining++;
        }

        HostedSweep? sweep = null;
        var openEdge = -1;
        var openSide = -1;

        while (remaining > 0)
        {
            if (sweep is null)
            {
                var start = FindStartEdge(unused, neighbours);
                if (start < 0) break;

                var startReference = ReadFreshReference(element, chainEdges[start].Signature);
                if (startReference is null)
                {
                    unused[start] = false;
                    remaining--;
                    continue;
                }

                try
                {
                    sweep = CreateHostedSweep(document, target, profileType, startReference);
                    if (sweep is null) firstError ??= "Профиль не создан";
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException exception)
                {
                    firstError ??= Describe(exception);
                    _logger.LogWarning(exception, "WallByFace: an edge did not start a profile.");
                    sweep = null;
                }

                unused[start] = false;
                remaining--;
                if (sweep is null) continue;

                createdIds.Add(ElementIdCompat.ToLong(sweep.Id));
                lengthMeters += chainEdges[start].LengthMeters;
                covered++;
                openEdge = start;
                openSide = FindOpenSide(neighbours, unused, start);
                continue;
            }

            var next = FindNextUnusedNeighbour(neighbours, unused, openEdge, openSide);
            if (next is null)
            {
                // The accepted part of the chain ends here: the next accepted edge starts a new profile.
                sweep = null;
                continue;
            }

            var neighbour = next.Value;
            var neighbourReference = ReadFreshReference(element, chainEdges[neighbour.Edge].Signature);
            if (neighbourReference is null)
            {
                unused[neighbour.Edge] = false;
                remaining--;
                continue;
            }

            try
            {
                sweep.AddSegment(neighbourReference);
                lengthMeters += chainEdges[neighbour.Edge].LengthMeters;
                covered++;
                openEdge = neighbour.Edge;
                openSide = 1 - neighbour.Side;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException exception)
            {
                firstError ??= Describe(exception);
                _logger.LogWarning(exception, "WallByFace: an edge did not extend a profile.");
            }

            unused[neighbour.Edge] = false;
            remaining--;
        }

        return new ChainCreation(createdIds, lengthMeters, covered, firstError);
    }

    /// <summary>
    ///     Builds the adjacency of the chain edges that are present in the current read: for every edge
    ///     and every one of its two endpoints, the edges that share that endpoint. The walk of the
    ///     incremental fallback follows these lists.
    /// </summary>
    private static List<(int Edge, int Side)>[,] BuildNeighbours(ElementEdge?[] freshEdges, double toleranceFeet)
    {
        var neighbours = new List<(int Edge, int Side)>[freshEdges.Length, 2];
        for (var index = 0; index < freshEdges.Length; index++)
        {
            neighbours[index, 0] = new List<(int Edge, int Side)>();
            neighbours[index, 1] = new List<(int Edge, int Side)>();
        }

        for (var first = 0; first < freshEdges.Length; first++)
        {
            if (freshEdges[first] is not { } firstEdge) continue;

            for (var second = first + 1; second < freshEdges.Length; second++)
            {
                if (freshEdges[second] is not { } secondEdge) continue;
                if (!TryShareEndpoint(firstEdge, secondEdge, toleranceFeet, out var firstSide, out var secondSide)) continue;

                neighbours[first, firstSide].Add((second, secondSide));
                neighbours[second, secondSide].Add((first, firstSide));
            }
        }

        return neighbours;
    }

    /// <summary>
    ///     Tells whether the two edges share an endpoint within the tolerance and on which side — start
    ///     is zero, end is one — the shared point lies.
    /// </summary>
    private static bool TryShareEndpoint(
        ElementEdge first,
        ElementEdge second,
        double toleranceFeet,
        out int firstSide,
        out int secondSide)
    {
        if (PointsMatch(first.Start, second.Start, toleranceFeet))
        {
            firstSide = 0;
            secondSide = 0;
            return true;
        }

        if (PointsMatch(first.Start, second.End, toleranceFeet))
        {
            firstSide = 0;
            secondSide = 1;
            return true;
        }

        if (PointsMatch(first.End, second.Start, toleranceFeet))
        {
            firstSide = 1;
            secondSide = 0;
            return true;
        }

        if (PointsMatch(first.End, second.End, toleranceFeet))
        {
            firstSide = 1;
            secondSide = 1;
            return true;
        }

        firstSide = -1;
        secondSide = -1;
        return false;
    }

    /// <summary>Tells whether the two points coincide within the tolerance.</summary>
    private static bool PointsMatch(XYZ first, XYZ second, double toleranceFeet)
    {
        var dx = first.X - second.X;
        var dy = first.Y - second.Y;
        var dz = first.Z - second.Z;
        return dx * dx + dy * dy + dz * dz <= toleranceFeet * toleranceFeet;
    }

    /// <summary>
    ///     Chooses the edge the next profile element starts from: an unused chain end (an edge with at
    ///     most one unused neighbour) or, when the rest of the chain is a closed loop, the first unused
    ///     edge in the chain order.
    /// </summary>
    private static int FindStartEdge(bool[] unused, List<(int Edge, int Side)>[,] neighbours)
    {
        var fallback = -1;
        for (var index = 0; index < unused.Length; index++)
        {
            if (!unused[index]) continue;

            if (fallback < 0) fallback = index;
            if (CountUnusedNeighbours(neighbours, unused, index) <= 1) return index;
        }

        return fallback;
    }

    /// <summary>The endpoint of a starting edge the walk continues from: the side with an unused neighbour.</summary>
    private static int FindOpenSide(List<(int Edge, int Side)>[,] neighbours, bool[] unused, int edge)
    {
        for (var side = 0; side < 2; side++)
        {
            foreach (var neighbour in neighbours[edge, side])
            {
                if (unused[neighbour.Edge]) return side;
            }
        }

        return 0;
    }

    /// <summary>The first unused edge adjacent to the given endpoint of the current edge.</summary>
    private static (int Edge, int Side)? FindNextUnusedNeighbour(
        List<(int Edge, int Side)>[,] neighbours,
        bool[] unused,
        int edge,
        int side)
    {
        foreach (var neighbour in neighbours[edge, side])
        {
            if (unused[neighbour.Edge]) return neighbour;
        }

        return null;
    }

    /// <summary>Counts the adjacent edges of an edge that are still unused.</summary>
    private static int CountUnusedNeighbours(List<(int Edge, int Side)>[,] neighbours, bool[] unused, int edge)
    {
        var count = 0;
        for (var side = 0; side < 2; side++)
        {
            foreach (var neighbour in neighbours[edge, side])
            {
                if (unused[neighbour.Edge]) count++;
            }
        }

        return count;
    }

    /// <summary>
    ///     Creates a hosted sweep from one reference — the first segment of an incremental profile. The
    ///     other overload creates a sweep from a whole chain of references; the reference array is never
    ///     empty: Revit accepts an empty one and creates a bogus element without a curve.
    /// </summary>
    private static HostedSweep? CreateHostedSweep(
        Document document,
        TargetKind target,
        ElementType profileType,
        Reference reference) => target switch
        {
            TargetKind.Fascia => document.Create.NewFascia((FasciaType)profileType, reference),
            TargetKind.Gutter => document.Create.NewGutter((GutterType)profileType, reference),
            TargetKind.SlabEdge => document.Create.NewSlabEdge((SlabEdgeType)profileType, reference),
            _ => null
        };

    /// <summary>Creates a hosted sweep along a whole chain of references in one call.</summary>
    private static HostedSweep? CreateHostedSweep(
        Document document,
        TargetKind target,
        ElementType profileType,
        ReferenceArray references)
    {
        if (references.Size == 0) return null;

        return target switch
        {
            TargetKind.Fascia => document.Create.NewFascia((FasciaType)profileType, references),
            TargetKind.Gutter => document.Create.NewGutter((GutterType)profileType, references),
            TargetKind.SlabEdge => document.Create.NewSlabEdge((SlabEdgeType)profileType, references),
            _ => null
        };
    }

    /// <summary>Reads the current reference of one edge, or <see langword="null" /> when it is gone.</summary>
    private static Reference? ReadFreshReference(Element element, string signature)
    {
        var fresh = ReadEdgesBySignature(element);
        return fresh.TryGetValue(signature, out var match) ? match.Reference : null;
    }

    /// <summary>Reads the element edges and indexes them by their signature.</summary>
    private static Dictionary<string, ElementEdge> ReadEdgesBySignature(Element element)
    {
        var map = new Dictionary<string, ElementEdge>(StringComparer.Ordinal);
        foreach (var edge in EdgeReader.ReadEdges(element)) map[edge.Signature] = edge;

        return map;
    }

    /// <summary>
    ///     Reads the signatures of the edges that already carry a hosted sweep of the profile category.
    ///     <see cref="Element.GetDependentElements" /> with the category filter returns exactly the
    ///     sweeps living on this host, and <c>HostedSweep.get_ReferenceCurve</c> returns a curve only
    ///     when the edge is covered by that sweep.
    /// </summary>
    private static HashSet<string> ReadOccupiedSignatures(
        Document document,
        Element element,
        BuiltInCategory category,
        IReadOnlyList<ElementEdge> edges)
    {
        var occupied = new HashSet<string>(StringComparer.Ordinal);

        var sweeps = new List<HostedSweep>();
        foreach (var dependentId in element.GetDependentElements(new ElementCategoryFilter(category)))
        {
            if (document.GetElement(dependentId) is HostedSweep sweep) sweeps.Add(sweep);
        }

        if (sweeps.Count == 0) return occupied;

        foreach (var edge in edges)
        {
            foreach (var sweep in sweeps)
            {
                Curve? curve;
                try
                {
                    curve = sweep.get_ReferenceCurve(edge.Reference);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException)
                {
                    // A sweep whose reference curve cannot be read covers no edge of this read.
                    curve = null;
                }

                if (curve is null) continue;

                occupied.Add(edge.Signature);
                break;
            }
        }

        return occupied;
    }

    /// <summary>
    ///     Reads the lowest elevation of the element in metres, the level the bottom rule compares the
    ///     edge endpoints with; <see langword="null" /> when the element has no bounding box.
    /// </summary>
    private static double? ReadMinimumZ(Element element)
    {
        var bounds = element.get_BoundingBox(null);
        return bounds is null ? null : bounds.Min.Z * FeetToMeters;
    }

    /// <summary>Tells whether the element is a valid host for the profile category.</summary>
    private static bool IsHostSupported(Element element, TargetKind target) => target switch
    {
        TargetKind.Fascia or TargetKind.Gutter => element is RoofBase,
        TargetKind.SlabEdge => element is Floor,
        _ => false
    };

    /// <summary>The category of the created hosted sweeps: it is what the existing profiles are read by.</summary>
    private static BuiltInCategory CategoryOf(TargetKind target) => target switch
    {
        TargetKind.Fascia => BuiltInCategory.OST_Fascia,
        TargetKind.Gutter => BuiltInCategory.OST_Gutter,
        TargetKind.SlabEdge => BuiltInCategory.OST_EdgeSlab,
        _ => BuiltInCategory.INVALID
    };

    /// <summary>
    ///     Describes a Revit exception for a result row: Revit often rejects a reference with an
    ///     application exception whose message is empty, so the exception type is used then.
    /// </summary>
    private static string Describe(Autodesk.Revit.Exceptions.ApplicationException exception) =>
        string.IsNullOrWhiteSpace(exception.Message) ? exception.GetType().Name : exception.Message;

    /// <summary>The reason a source element cannot host the profile category.</summary>
    private static string HostMismatchMessage(TargetKind target)
    {
        var hostPlural = target switch
        {
            TargetKind.Fascia or TargetKind.Gutter => "крыш",
            _ => "перекрытий"
        };

        return "Исходный элемент не " + TargetText.HostName(target)
                                    + ": «" + TargetText.Name(target) + "» создаётся по кромкам " + hostPlural;
    }

    /// <summary>
    ///     Builds the profile of a railing along its path. A railing cannot host a hosted sweep itself —
    ///     its visible lamella is generated from the railing type and has no solid body — so its path
    ///     curves become model lines of the helper style and the profile is created on the references of
    ///     those lines. The helper lines stay in the model: they are the host of the profile.
    /// </summary>
    /// <remarks>
    ///     The path must be horizontal and planar: it is rebuilt in a horizontal sketch plane, and a
    ///     sloped railing path (a railing on stairs) is reported as skipped instead of guessed. The
    ///     second run does not duplicate anything: a helper line of the previous run is matched by the
    ///     canonical curve signature, and an occupied line (one that already hosts a profile of the
    ///     target category) is skipped.
    /// </remarks>
    private void BuildRailingProfiles(
        Document document,
        Railing railing,
        BuildRow row,
        TargetKind target,
        ElementType profileType,
        EdgeRule rule)
    {
        IReadOnlyList<Curve> path;
        try
        {
            path = ReadRailingPath(railing);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "WallByFace: трасса ограждения {ElementId} недоступна.", row.ElementId);
            row.Status = BuildStatus.Skipped;
            row.Message = "Трасса ограждения недоступна";
            return;
        }

        if (path.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "Нет трассы ограждения";
            return;
        }

        var pathRange = ReadZRange(path);
        var horizontalToleranceFeet = rule.ToleranceMeters / FeetToMeters;
        if (pathRange.Max - pathRange.Min > horizontalToleranceFeet)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "Трасса ограждения не горизонтальна: служебные линии-основы создаются только по горизонтальной трассе";
            return;
        }

        var minimumZMeters = pathRange.Min * FeetToMeters;
        var curves = new List<Curve>(path.Count);
        var candidates = new List<EdgeCandidate>(path.Count);
        var signatures = new List<string>(path.Count);
        foreach (var curve in path)
        {
            if (!curve.IsBound) continue;

            var candidate = ToCandidate(curve);
            if (candidate.LengthMeters < rule.MinimumLengthMeters) continue;

            curves.Add(curve);
            candidates.Add(candidate);
            signatures.Add(HelperProfileHosts.SignatureOf(curve));
        }

        var selected = new List<int>(candidates.Count);
        for (var index = 0; index < candidates.Count; index++)
        {
            if (EdgeSelector.IsSelected(candidates[index], rule, minimumZMeters)) selected.Add(index);
        }

        if (selected.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = rule.Mode == EdgeMode.Bottom
                ? "Нет нижних кромок у элемента"
                : "Нет кромок, подходящих под правило";
            return;
        }

        // The helper lines of a previous run: a line of this run is reused, a line already covered by a
        // profile of the target category (the occupancy mark on the profile element) is skipped, so a
        // repeated run complements the contour instead of duplicating it.
        Category? style = null;
        var existingBySignature = new Dictionary<string, HelperLine>(StringComparer.Ordinal);
        var occupied = _occupiedSignatures ?? ProfileHostMarks.ReadOccupiedSignatures(document, target);
        try
        {
            style = HelperProfileHosts.FindLineStyle(document);
            if (style is not null)
            {
                foreach (var previous in HelperProfileHosts.FindExistingLines(document, style))
                {
                    var reference = HelperProfileHosts.ReadReference(previous.Element);
                    existingBySignature[previous.Signature] = new HelperLine(previous.Element, reference, previous.Signature);
                }
            }
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "WallByFace: служебные линии-основы не прочитаны.");
        }

        var free = new List<int>(selected.Count);
        foreach (var index in selected)
        {
            if (!occupied.Contains(signatures[index])) free.Add(index);
        }

        if (free.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "Все подходящие кромки уже заняты профилями ("
                          + selected.Count.ToString(CultureInfo.InvariantCulture) + ")";
            return;
        }

        var freeCandidates = new List<EdgeCandidate>(free.Count);
        foreach (var index in free) freeCandidates.Add(candidates[index]);
        var chains = EdgeChainBuilder.Build(freeCandidates, rule.ToleranceMeters);

        var createdIds = new List<long>();
        var lengthMeters = 0.0;
        var coveredEdges = 0;
        string? firstError = null;

        var helperStyle = style ?? HelperProfileHosts.GetOrCreateLineStyle(document);
        foreach (var chain in chains)
        {
            var chainEdgeIndices = new List<int>(chain.EdgeIndices.Count);
            foreach (var chainIndex in chain.EdgeIndices) chainEdgeIndices.Add(free[chainIndex]);

            var creation = CreateRailingChainProfile(
                document,
                railing,
                target,
                profileType,
                chainEdgeIndices,
                signatures,
                existingBySignature,
                helperStyle,
                candidates,
                firstError);
            firstError = creation.FirstError;
            createdIds.AddRange(creation.CreatedIds);
            lengthMeters += creation.LengthMeters;
            coveredEdges += creation.CoveredEdgeCount;
            foreach (var signature in creation.CoveredSignatures) occupied.Add(signature);
        }

        row.CreatedIds.AddRange(createdIds);
        row.LengthMeters = Math.Round(lengthMeters, 4);

        if (createdIds.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = firstError is { Length: > 0 } ? firstError : "Кромки не стали профилями";
            return;
        }

        row.Status = BuildStatus.Built;
        var helperCount = CountHelperLines(document, signatures, free);
        if (coveredEdges < free.Count)
        {
            row.Message = firstError is { Length: > 0 }
                ? "Не все кромки стали профилями: " + firstError
                : "Не все кромки стали профилями";
        }
        else if (helperCount > 0)
        {
            row.Message = "Служебные линии-основы: " + helperCount.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    ///     Creates the profile of one chain of path curves: the host line of every edge is taken from the
    ///     previous run or created, then the whole chain is tried as one reference array and, when Revit
    ///     rejects it, the edges are created one by one. Helper lines created for edges that did not
    ///     become a profile are removed again, so a failed edge leaves no junk line in the model.
    /// </summary>
    private ChainCreation CreateRailingChainProfile(
        Document document,
        Railing railing,
        TargetKind target,
        ElementType profileType,
        IReadOnlyList<int> pathIndices,
        IReadOnlyList<string> signatures,
        IReadOnlyDictionary<string, HelperLine> existingBySignature,
        Category helperStyle,
        IReadOnlyList<EdgeCandidate> candidates,
        string? firstError)
    {
        var createdIds = new List<long>();
        var lengthMeters = 0.0;
        var covered = 0;

        IReadOnlyList<Curve> freshPath;
        try
        {
            freshPath = ReadRailingPath(railing);
        }
        catch (Exception exception)
        {
            return new ChainCreation(createdIds, lengthMeters, covered, firstError ?? exception.Message);
        }

        var freshBySignature = IndexCurves(freshPath);
        var hosts = new List<(int PathIndex, Reference Reference, HelperLine? CreatedLine)>(pathIndices.Count);

        foreach (var pathIndex in pathIndices)
        {
            var signature = signatures[pathIndex];
            Reference? reference = null;
            HelperLine? createdLine = null;

            if (existingBySignature.TryGetValue(signature, out var existingLine))
            {
                reference = HelperProfileHosts.ReadReference(existingLine.Element);
            }

            if (reference is null)
            {
                if (!freshBySignature.ContainsKey(signature)) continue;

                try
                {
                    createdLine = HelperProfileHosts.CreateLine(document, freshBySignature[signature], helperStyle);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException exception)
                {
                    firstError ??= Describe(exception);
                    _logger.LogWarning(exception, "WallByFace: служебная линия-основа не создана.");
                }

                if (createdLine is null) continue;
                reference = createdLine.Reference;
            }

            if (reference is null) continue;

            hosts.Add((pathIndex, reference, createdLine));
        }

        if (hosts.Count == 0) return new ChainCreation(createdIds, lengthMeters, covered, firstError);

        try
        {
            var array = new ReferenceArray();
            foreach (var host in hosts) array.Append(host.Reference);

            var created = CreateHostedSweep(document, target, profileType, array);
            if (created is not null)
            {
                createdIds.Add(ElementIdCompat.ToLong(created.Id));
                foreach (var host in hosts) lengthMeters += candidates[host.PathIndex].LengthMeters;

                // The occupancy mark of the profile: which path curves it covers, so the next run skips them.
                var coveredPathSignatures = new List<string>(hosts.Count);
                foreach (var host in hosts) coveredPathSignatures.Add(signatures[host.PathIndex]);
                ProfileHostMarks.Mark(created, coveredPathSignatures);

                return new ChainCreation(createdIds, lengthMeters, hosts.Count, firstError, coveredPathSignatures);
            }

            firstError ??= "Профиль не создан";
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException exception)
        {
            firstError ??= Describe(exception);
            _logger.LogWarning(exception, "WallByFace: цепочка трассы ограждения не стала профилем.");
        }

        var coveredSignatures = new HashSet<string>(StringComparer.Ordinal);
        foreach (var host in hosts)
        {
            try
            {
                var created = CreateHostedSweep(document, target, profileType, host.Reference);
                if (created is null) continue;

                createdIds.Add(ElementIdCompat.ToLong(created.Id));
                lengthMeters += candidates[host.PathIndex].LengthMeters;
                covered++;
                coveredSignatures.Add(signatures[host.PathIndex]);
                ProfileHostMarks.Mark(created, new[] { signatures[host.PathIndex] });
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException exception)
            {
                firstError ??= Describe(exception);
                _logger.LogWarning(exception, "WallByFace: кромка трассы ограждения не стала профилем.");
            }
        }

        // A helper line of this run whose edge got no profile is junk in the model: remove it again. The
        // lines of a previous run stay: they may still be completed by a later run.
        foreach (var host in hosts)
        {
            if (host.CreatedLine is null) continue;
            if (coveredSignatures.Contains(signatures[host.PathIndex])) continue;

            try
            {
                document.Delete(host.CreatedLine.Element.Id);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // A line Revit refuses to delete is left to the user; the row already reports the failure.
            }
        }

        return new ChainCreation(createdIds, lengthMeters, covered, firstError, coveredSignatures.ToList());
    }

    /// <summary>Reads the path curves of a railing, dropping the null ones.</summary>
    private static IReadOnlyList<Curve> ReadRailingPath(Railing railing)
    {
        var path = railing.GetPath();
        if (path is null) return Array.Empty<Curve>();

        var curves = new List<Curve>(path.Count);
        foreach (var curve in path)
        {
            if (curve is not null) curves.Add(curve);
        }

        return curves;
    }

    /// <summary>Indexes the path curves by their canonical signature.</summary>
    private static Dictionary<string, Curve> IndexCurves(IReadOnlyList<Curve> curves)
    {
        var map = new Dictionary<string, Curve>(StringComparer.Ordinal);
        foreach (var curve in curves)
        {
            if (!curve.IsBound) continue;

            var signature = HelperProfileHosts.SignatureOf(curve);
            if (!map.ContainsKey(signature)) map.Add(signature, curve);
        }

        return map;
    }

    /// <summary>Reads the world Z range of a list of curves from their tessellation, in feet.</summary>
    private static (double Min, double Max) ReadZRange(IReadOnlyList<Curve> curves)
    {
        var min = double.MaxValue;
        var max = double.MinValue;

        foreach (var curve in curves)
        {
            foreach (var point in curve.Tessellate())
            {
                min = Math.Min(min, point.Z);
                max = Math.Max(max, point.Z);
            }
        }

        if (min <= max) return (min, max);

        foreach (var curve in curves)
        {
            var start = curve.GetEndPoint(0);
            var end = curve.GetEndPoint(1);
            min = Math.Min(min, Math.Min(start.Z, end.Z));
            max = Math.Max(max, Math.Max(start.Z, end.Z));
        }

        return (min, max);
    }

    /// <summary>Snapshots a path curve for the core edge rule: the length and the endpoints in metres.</summary>
    private static EdgeCandidate ToCandidate(Curve curve)
    {
        var start = curve.GetEndPoint(0);
        var end = curve.GetEndPoint(1);

        return new EdgeCandidate(
            curve.Length * FeetToMeters,
            start.X * FeetToMeters,
            start.Y * FeetToMeters,
            start.Z * FeetToMeters,
            end.X * FeetToMeters,
            end.Y * FeetToMeters,
            end.Z * FeetToMeters);
    }

    /// <summary>
    ///     Counts the helper lines of the run in the model: the lines whose signature is one of the
    ///     selected path curves. The count is reported in the row so the user knows what appeared in the
    ///     model besides the profiles.
    /// </summary>
    private static int CountHelperLines(Document document, IReadOnlyList<string> signatures, IReadOnlyList<int> edgeIndices)
    {
        try
        {
            var style = HelperProfileHosts.FindLineStyle(document);
            if (style is null) return 0;

            var wanted = new HashSet<string>(StringComparer.Ordinal);
            foreach (var index in edgeIndices) wanted.Add(signatures[index]);

            var count = 0;
            foreach (var line in HelperProfileHosts.FindExistingLines(document, style))
            {
                if (wanted.Contains(line.Signature)) count++;
            }

            return count;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>What one chain creation produced: the ids, the total length and the edges it covers.</summary>
    private sealed class ChainCreation
    {
        public ChainCreation(
            List<long> createdIds,
            double lengthMeters,
            int coveredEdgeCount,
            string? firstError,
            IReadOnlyList<string>? coveredSignatures = null)
        {
            CreatedIds = createdIds;
            LengthMeters = lengthMeters;
            CoveredEdgeCount = coveredEdgeCount;
            FirstError = firstError;
            CoveredSignatures = coveredSignatures ?? Array.Empty<string>();
        }

        /// <summary>The ids of the profiles created for the chain.</summary>
        public List<long> CreatedIds { get; }

        /// <summary>The total length of the chain edges that became profiles, in metres.</summary>
        public double LengthMeters { get; }

        /// <summary>The number of chain edges that became profile segments.</summary>
        public int CoveredEdgeCount { get; }

        /// <summary>The first Revit error of the chain; <see langword="null" /> when every creation worked.</summary>
        public string? FirstError { get; }

        /// <summary>
        ///     The path curve signatures the created profiles cover — the helper-line edges of the railing
        ///     engine; empty for the native roof/floor engine, whose occupancy is read from the host.
        /// </summary>
        public IReadOnlyList<string> CoveredSignatures { get; }
    }
}
