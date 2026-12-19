using System.Collections.Generic;

namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     A group of elements whose geometry coincides (directly or through a chain of coincident pairs),
///     whose location axes lie on one line, or whose shared nested components carry the same
///     classification code as their parent. One element of the group is the «primary» — the one to keep;
///     every other member is a duplicate that adds a superfluous record (and volume) to the quantity
///     schedules.
/// </summary>
public sealed class DuplicateCluster
{
    /// <summary>Creates a cluster.</summary>
    /// <param name="number">The 1-based group number shown in the results table.</param>
    /// <param name="primary">The primary element: the group's topmost parent, otherwise the smallest readable id.</param>
    /// <param name="members">Every element of the group; the primary is the first member.</param>
    /// <param name="kind">Why the group is a duplicate: coincident geometry or a nested code duplicate.</param>
    public DuplicateCluster(
        int number,
        ElementSnapshot primary,
        IReadOnlyList<DuplicateMember> members,
        DuplicateKind kind = DuplicateKind.Geometry)
    {
        Number = number;
        Primary = primary;
        Members = members;
        Kind = kind;
    }

    /// <summary>The 1-based group number shown in the results table.</summary>
    public int Number { get; }

    /// <summary>
    ///     The primary element: for a nested group the parent (the nested components cannot exist without
    ///     it); otherwise the member with the smallest readable id — on Revit 2022/2023 ids above the
    ///     int32 range are read as negative and therefore sort after the readable ones.
    /// </summary>
    public ElementSnapshot Primary { get; }

    /// <summary>Every element of the group; the primary is the first member.</summary>
    public IReadOnlyList<DuplicateMember> Members { get; }

    /// <summary>Why the group is a duplicate: coincident geometry or a nested code duplicate.</summary>
    public DuplicateKind Kind { get; }

    /// <summary>Whether the group's members are a parent and its shared nested components.</summary>
    public bool IsNested => Kind == DuplicateKind.Nested;

    /// <summary>Whether the group was matched by the location axes of its members.</summary>
    public bool IsAxis => Kind == DuplicateKind.Axis;
}
