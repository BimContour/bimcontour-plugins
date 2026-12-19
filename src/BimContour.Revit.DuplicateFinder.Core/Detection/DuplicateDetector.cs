using System;
using System.Collections.Generic;
using BimContour.Revit.DuplicateFinder.Core.Geometry;
using BimContour.Revit.DuplicateFinder.Core.Units;

namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     Finds elements that are counted twice in the quantity schedules. Three criteria are combined:
///     (1) the elements' geometry coincides within a tolerance — «элемент в элементе»; only elements of
///     one category are compared, because only then do they add records to the same schedule;
///     (2) the elements' location axes lie on one line — a sloped copy of a beam keeps the axis but
///     loses the box, so the box rule alone misses it;
///     (3) a shared nested component carries the same classification code as its parent, so the code
///     schedule lists the parent and the component as two records even when the boxes differ (the
///     parent usually has a frame around the leaf). The matched pairs are merged into groups.
/// </summary>
public sealed class DuplicateDetector
{
    /// <summary>
    ///     The smallest spatial grid cell used by the broad phase. With a zero tolerance two identical
    ///     boxes still land in the same cell; the refinement step then requires exact equality.
    /// </summary>
    private const double MinimumCellSize = 0.01;

    private const int NeighbourRadius = 1;

    /// <summary>
    ///     Runs the duplicate detection. The geometric broad phase walks a spatial grid with a cell of
    ///     the tolerance size, so the whole model is checked in near-linear time; the refinement compares
    ///     the centres and the sizes per axis of elements of one category. The axis pass then matches
    ///     linear elements of one category whose location axes lie on one line, whatever their boxes.
    ///     The nested pass links a shared nested component to its parent when both carry the same
    ///     classification code, whatever their categories. Coincident pairs (including chains A≈B, B≈C),
    ///     axis pairs and nested pairs are grouped together. The input order does not affect the result.
    /// </summary>
    /// <param name="elements">Every element of the document.</param>
    /// <param name="options">The tolerance, the host filter and the nested-code flag; defaults when omitted.</param>
    /// <exception cref="ArgumentNullException"><paramref name="elements" /> is <see langword="null" />.</exception>
    public DuplicateReport Detect(IReadOnlyList<ElementSnapshot> elements, DuplicateDetectionOptions? options = null)
    {
        if (elements is null) throw new ArgumentNullException(nameof(elements));

        options ??= new DuplicateDetectionOptions();
        var tolerance = options.Tolerance > 0 ? options.Tolerance : 0;

        var snapshots = new List<ElementSnapshot>(elements.Count);
        foreach (var element in elements)
        {
            // An element without a measurable box takes no part in the comparison but is counted, so the
            // user sees why an element they expected in the results is missing.
            if (element is not null && element.HasGeometry) snapshots.Add(element);
        }

        var elementsWithoutGeometry = elements.Count - snapshots.Count;
        if (snapshots.Count < 2)
            return new DuplicateReport(Array.Empty<DuplicateCluster>(), elements.Count, elementsWithoutGeometry);

        var unionFind = new UnionFind(snapshots.Count);
        FindCoincidentPairs(snapshots, options, tolerance, unionFind);

        var axisLinked = new bool[snapshots.Count];
        FindAxisPairs(snapshots, options, tolerance, unionFind, axisLinked);

        // The nested components are matched among all elements with geometry: a parent that has no box
        // cannot be «схлопнут» with its component, but the code duplicate still exists. The two elements
        // of a nested pair are normally both readable, so the geometry list is enough in practice.
        var nestedChildren = new bool[snapshots.Count];
        if (options.DetectNestedByCode)
            FindNestedCodePairs(snapshots, unionFind, nestedChildren, BuildExcludedCodes(options.ExcludedCodes));

        return BuildReport(
            snapshots,
            unionFind,
            tolerance,
            elements.Count,
            elementsWithoutGeometry,
            nestedChildren,
            axisLinked,
            options.PreferFilledCodeAsPrimary);
    }

    private static void FindCoincidentPairs(
        List<ElementSnapshot> elements,
        DuplicateDetectionOptions options,
        double tolerance,
        UnionFind unionFind)
    {
        var cellSize = tolerance > MinimumCellSize ? tolerance : MinimumCellSize;
        var grid = new Dictionary<GridCell, List<int>>();

        for (var index = 0; index < elements.Count; index++)
        {
            var cell = GridCell.Of(elements[index].Bounds.Center, cellSize);

            for (var offsetX = -NeighbourRadius; offsetX <= NeighbourRadius; offsetX++)
                for (var offsetY = -NeighbourRadius; offsetY <= NeighbourRadius; offsetY++)
                    for (var offsetZ = -NeighbourRadius; offsetZ <= NeighbourRadius; offsetZ++)
                    {
                        if (!grid.TryGetValue(cell.Offset(offsetX, offsetY, offsetZ), out var neighbours)) continue;

                        foreach (var other in neighbours)
                        {
                            // The geometric rule compares elements of one category only: the same box
                            // from two categories (a door and a window in one opening) is not a second
                            // record of one schedule.
                            if (elements[index].CategoryId != elements[other].CategoryId) continue;
                            if (!IsCandidate(elements[index], elements[other], tolerance)) continue;
                            if (!HostsCompatible(elements[index], elements[other], options.SameHostWallOnly)) continue;

                            if (!BoxComparer.Compare(elements[index].Bounds, elements[other].Bounds, tolerance).IsMatch)
                                continue;

                            unionFind.Union(index, other);
                        }
                    }

            // The current element joins the grid after the checks, so every pair is compared exactly once.
            if (!grid.TryGetValue(cell, out var bucket))
            {
                bucket = new List<int>(4);
                grid.Add(cell, bucket);
            }

            bucket.Add(index);
        }
    }

    /// <summary>
    ///     Links elements of one category whose straight location axes lie on one line: the axes are almost
    ///     parallel, pass within the tolerance and share most of the shorter axis. A sloped copy of a beam
    ///     keeps the axis but loses the box, so the box rule alone misses it. Elements without a straight
    ///     location curve (walls, floors, in-place families) take no part in this pass.
    /// </summary>
    private static void FindAxisPairs(
        List<ElementSnapshot> elements,
        DuplicateDetectionOptions options,
        double tolerance,
        UnionFind unionFind,
        bool[] axisLinked)
    {
        var byCategory = new Dictionary<long, List<int>>();
        for (var index = 0; index < elements.Count; index++)
        {
            if (!elements[index].HasAxis) continue;

            var categoryId = elements[index].CategoryId;
            if (!byCategory.TryGetValue(categoryId, out var indices))
            {
                indices = new List<int>();
                byCategory.Add(categoryId, indices);
            }

            indices.Add(index);
        }

        foreach (var indices in byCategory.Values)
        {
            if (indices.Count < 2) continue;

            FindAxisPairsInCategory(elements, indices, options, tolerance, unionFind, axisLinked);
        }
    }

    /// <summary>
    ///     The axis pairs of one category, found with a sweep over the minimum X of the axes: only the
    ///     elements whose X range reaches the current one can be close to it. The X sweep keeps the pass
    ///     near-linear on realistic models; the Y and Z ranges and the tolerance finish the selection.
    /// </summary>
    private static void FindAxisPairsInCategory(
        List<ElementSnapshot> elements,
        List<int> indices,
        DuplicateDetectionOptions options,
        double tolerance,
        UnionFind unionFind,
        bool[] axisLinked)
    {
        var axisBounds = new Bounds3[elements.Count];
        foreach (var index in indices) axisBounds[index] = new Bounds3(elements[index].Axis.Start, elements[index].Axis.End);

        indices.Sort((left, right) => axisBounds[left].Min.X.CompareTo(axisBounds[right].Min.X));

        var active = new List<int>();
        foreach (var index in indices)
        {
            var currentBounds = axisBounds[index];
            var currentMinimumX = currentBounds.Min.X - tolerance;
            for (var activeIndex = active.Count - 1; activeIndex >= 0; activeIndex--)
            {
                if (axisBounds[active[activeIndex]].Max.X < currentMinimumX) active.RemoveAt(activeIndex);
            }

            foreach (var other in active)
            {
                if (!AxisRangesMayOverlap(currentBounds, axisBounds[other], tolerance)) continue;
                if (!HostsCompatible(elements[index], elements[other], options.SameHostWallOnly)) continue;

                if (!AxisComparer.Compare(elements[index].Axis, elements[other].Axis, tolerance).IsMatch) continue;

                // A pair already linked by the boxes is reported as a geometric duplicate: the axis pass
                // only marks the groups it had to find itself.
                if (unionFind.Find(index) == unionFind.Find(other)) continue;

                unionFind.Union(index, other);
                axisLinked[index] = true;
                axisLinked[other] = true;
            }

            active.Add(index);
        }
    }

    /// <summary>
    ///     A cheap necessary condition of an axis pair: the axes cannot pass within the tolerance when
    ///     their Y or Z ranges are further apart than that.
    /// </summary>
    private static bool AxisRangesMayOverlap(Bounds3 first, Bounds3 second, double tolerance) =>
        first.Min.Y - tolerance <= second.Max.Y
        && second.Min.Y - tolerance <= first.Max.Y
        && first.Min.Z - tolerance <= second.Max.Z
        && second.Min.Z - tolerance <= first.Max.Z;

    /// <summary>
    ///     Links a shared nested component to its parent when both carry the same non-empty
    ///     classification code: such a component is scheduled as a second record with the same code, so
    ///     its volume is counted twice. The component's box may differ from the parent's (the parent
    ///     usually also holds the frame), which is why geometry alone misses this case. The categories of
    ///     the pair are not compared: a nested component may belong to another category than its parent
    ///     and is still scheduled twice. Placeholder codes from <paramref name="excludedCodes" /> never
    ///     make such a pair a duplicate.
    /// </summary>
    private static void FindNestedCodePairs(
        List<ElementSnapshot> elements,
        UnionFind unionFind,
        bool[] nestedChildren,
        HashSet<string> excludedCodes)
    {
        var indexById = new Dictionary<long, int>(elements.Count);
        for (var index = 0; index < elements.Count; index++)
        {
            var id = elements[index].ElementId;
            if (!indexById.ContainsKey(id)) indexById.Add(id, index);
        }

        for (var index = 0; index < elements.Count; index++)
        {
            var child = elements[index];
            if (child.SuperComponentId <= 0 || child.SuperComponentId == child.ElementId) continue;
            if (!indexById.TryGetValue(child.SuperComponentId, out var parentIndex)) continue;
            if (excludedCodes.Contains(child.ClassificationCode)) continue;

            var parent = elements[parentIndex];
            if (!CodesEqual(child.ClassificationCode, parent.ClassificationCode)) continue;

            unionFind.Union(index, parentIndex);
            nestedChildren[index] = true;
        }
    }

    /// <summary>Normalizes the user's exclusion list: trimmed, non-empty, case-insensitive.</summary>
    private static HashSet<string> BuildExcludedCodes(IReadOnlyCollection<string>? codes)
    {
        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (codes is null) return excluded;

        foreach (var code in codes)
        {
            if (string.IsNullOrWhiteSpace(code)) continue;

            excluded.Add(code.Trim());
        }

        return excluded;
    }

    /// <summary>Both codes must be filled and equal ignoring case; an empty code never matches.</summary>
    private static bool CodesEqual(string first, string second) =>
        first.Length > 0
        && second.Length > 0
        && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     The necessary condition of a coincident pair: with the centres compared without permutation,
    ///     every axis offset must stay within the tolerance. It keeps the refinement step to the few
    ///     pairs that share a grid neighbourhood.
    /// </summary>
    private static bool IsCandidate(ElementSnapshot first, ElementSnapshot second, double tolerance)
    {
        var firstCenter = first.Bounds.Center;
        var secondCenter = second.Bounds.Center;

        return Math.Abs(firstCenter.X - secondCenter.X) <= tolerance
            && Math.Abs(firstCenter.Y - secondCenter.Y) <= tolerance
            && Math.Abs(firstCenter.Z - secondCenter.Z) <= tolerance;
    }

    /// <summary>
    ///     Applies the «одна основа» rule: a pair is rejected only when both hosts are known and differ.
    ///     An element that does not report a host (an in-place family, a non-hosted element) is matched by
    ///     its geometry alone.
    /// </summary>
    private static bool HostsCompatible(ElementSnapshot first, ElementSnapshot second, bool sameHostWallOnly)
    {
        if (!sameHostWallOnly) return true;
        if (first.HostId <= 0 || second.HostId <= 0) return true;

        return first.HostId == second.HostId;
    }

    /// <summary>
    ///     Orders elements by their id the way the report shows them: the ids read as non-negative come
    ///     first (ascending), then the ids Revit 2022/2023 returns as negative because its int32 API
    ///     cannot represent a 64-bit id. That keeps the «Основной» element readable and selectable and
    ///     keeps the order deterministic on the older versions.
    /// </summary>
    private static int CompareElementIds(long left, long right)
    {
        var leftIsReadable = left >= 0;
        var rightIsReadable = right >= 0;
        if (leftIsReadable != rightIsReadable) return leftIsReadable ? -1 : 1;

        return left.CompareTo(right);
    }

    private static DuplicateReport BuildReport(
        List<ElementSnapshot> elements,
        UnionFind unionFind,
        double tolerance,
        int elementCount,
        int elementsWithoutGeometry,
        bool[] nestedChildren,
        bool[] axisLinked,
        bool preferFilledCodeAsPrimary)
    {
        var groups = new Dictionary<int, List<int>>();
        for (var index = 0; index < elements.Count; index++)
        {
            var root = unionFind.Find(index);
            if (!groups.TryGetValue(root, out var members))
            {
                members = new List<int>(2);
                groups.Add(root, members);
            }

            members.Add(index);
        }

        var prepared = new List<DuplicateClusterBuilder>(groups.Count);
        foreach (var members in groups.Values)
        {
            if (members.Count < 2) continue;

            members.Sort((left, right) => CompareElementIds(elements[left].ElementId, elements[right].ElementId));

            var isNested = false;
            foreach (var index in members)
            {
                if (!nestedChildren[index]) continue;
                isNested = true;
                break;
            }

            var isAxis = false;
            if (!isNested)
            {
                foreach (var index in members)
                {
                    if (!axisLinked[index]) continue;
                    isAxis = true;
                    break;
                }
            }

            // A nested group is kept by its parent: the component cannot exist without it. In every
            // other group the primary is the first element in id order, unless the filled-code
            // preference picks a readable member whose classification code is filled.
            var primaryIndex = members[0];
            if (isNested)
            {
                foreach (var index in members)
                {
                    if (nestedChildren[index]) continue;
                    primaryIndex = index;
                    break;
                }
            }
            else if (preferFilledCodeAsPrimary)
            {
                var candidate = -1;
                var hasReadable = false;
                foreach (var index in members)
                {
                    var element = elements[index];
                    if (element.ElementId < 0) break;

                    hasReadable = true;
                    if (element.ClassificationCode.Length == 0) continue;

                    candidate = index;
                    break;
                }

                if (candidate >= 0)
                {
                    primaryIndex = candidate;
                }
                else if (!hasReadable)
                {
                    // On Revit 2022/2023 a group may consist of unreadable negative ids only: keep
                    // the smallest one unless another member carries the classification code.
                    foreach (var index in members)
                    {
                        if (elements[index].ClassificationCode.Length == 0) continue;

                        primaryIndex = index;
                        break;
                    }
                }
            }

            var ordered = new List<int>(members.Count) { primaryIndex };
            foreach (var index in members)
            {
                if (index != primaryIndex) ordered.Add(index);
            }

            var primary = elements[primaryIndex];
            var clusterMembers = new List<DuplicateMember>(ordered.Count);
            for (var position = 0; position < ordered.Count; position++)
            {
                var element = elements[ordered[position]];
                var match = BoxComparer.Compare(primary.Bounds, element.Bounds, tolerance);

                clusterMembers.Add(new DuplicateMember(
                    element,
                    isPrimary: position == 0,
                    centerDeviationMm: UnitConverter.FeetToMillimeters(match.CenterDeviation),
                    sizeDeviationMm: UnitConverter.FeetToMillimeters(match.SizeDeviation),
                    overlapPercent: match.OverlapRatio * 100));
            }

            prepared.Add(new DuplicateClusterBuilder(
                primary,
                clusterMembers,
                isNested ? DuplicateKind.Nested : isAxis ? DuplicateKind.Axis : DuplicateKind.Geometry));
        }

        // Groups are numbered in the order of their primary element ids, so a repeated run on an unchanged
        // document produces the same table, and the numbers do not jump around while the user filters.
        prepared.Sort((left, right) => CompareElementIds(left.Primary.ElementId, right.Primary.ElementId));

        var clusters = new List<DuplicateCluster>(prepared.Count);
        for (var index = 0; index < prepared.Count; index++)
        {
            clusters.Add(new DuplicateCluster(
                index + 1,
                prepared[index].Primary,
                prepared[index].Members,
                prepared[index].Kind));
        }

        return new DuplicateReport(clusters, elementCount, elementsWithoutGeometry);
    }

    private readonly struct DuplicateClusterBuilder
    {
        public DuplicateClusterBuilder(
            ElementSnapshot primary,
            IReadOnlyList<DuplicateMember> members,
            DuplicateKind kind)
        {
            Primary = primary;
            Members = members;
            Kind = kind;
        }

        public ElementSnapshot Primary { get; }

        public IReadOnlyList<DuplicateMember> Members { get; }

        public DuplicateKind Kind { get; }
    }

    /// <summary>A cell of the spatial grid used by the broad phase.</summary>
    private readonly struct GridCell : IEquatable<GridCell>
    {
        private GridCell(long x, long y, long z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        private long X { get; }

        private long Y { get; }

        private long Z { get; }

        public static GridCell Of(Point3 point, double cellSize) => new(
            (long)Math.Floor(point.X / cellSize),
            (long)Math.Floor(point.Y / cellSize),
            (long)Math.Floor(point.Z / cellSize));

        public GridCell Offset(long x, long y, long z) => new(X + x, Y + y, Z + z);

        /// <inheritdoc />
        public bool Equals(GridCell other) => X == other.X && Y == other.Y && Z == other.Z;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is GridCell other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                var hash = X.GetHashCode();
                hash = (hash * 397) ^ Y.GetHashCode();
                hash = (hash * 397) ^ Z.GetHashCode();
                return hash;
            }
        }
    }

    /// <summary>Disjoint-set structure: matched pairs are merged into one duplicate group.</summary>
    private sealed class UnionFind
    {
        private readonly int[] _parent;
        private readonly int[] _rank;

        public UnionFind(int count)
        {
            _parent = new int[count];
            _rank = new int[count];
            for (var index = 0; index < count; index++) _parent[index] = index;
        }

        public int Find(int index)
        {
            while (_parent[index] != index)
            {
                _parent[index] = _parent[_parent[index]];
                index = _parent[index];
            }

            return index;
        }

        public void Union(int left, int right)
        {
            var leftRoot = Find(left);
            var rightRoot = Find(right);
            if (leftRoot == rightRoot) return;

            if (_rank[leftRoot] < _rank[rightRoot])
            {
                var swap = leftRoot;
                leftRoot = rightRoot;
                rightRoot = swap;
            }

            _parent[rightRoot] = leftRoot;
            if (_rank[leftRoot] == _rank[rightRoot]) _rank[leftRoot]++;
        }
    }
}
