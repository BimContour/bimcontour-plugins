using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>The node kind of a classification condition tree.</summary>
public enum ConditionNodeKind
{
    /// <summary>All children must match.</summary>
    And,

    /// <summary>At least one child must match.</summary>
    Or,

    /// <summary>A comparison of one element property.</summary>
    Leaf
}

/// <summary>
///     A node of the report model's classification rule tree. The tree combines leaf conditions
///     with <c>and</c>/<c>or</c>; the exported model nests an <c>or</c> of one-condition
///     <c>and</c> groups for the «properties» method.
/// </summary>
public sealed class ConditionNode
{
    private static readonly IReadOnlyList<ConditionNode> NoChildren = Array.Empty<ConditionNode>();

    private ConditionNode(
        ConditionNodeKind kind,
        ClassificationCondition? condition,
        IReadOnlyList<ConditionNode>? children)
    {
        Kind = kind;
        Condition = condition;
        Children = children ?? NoChildren;
    }

    /// <summary>The node kind.</summary>
    public ConditionNodeKind Kind { get; }

    /// <summary>The leaf condition for <see cref="ConditionNodeKind.Leaf" />; otherwise null.</summary>
    public ClassificationCondition? Condition { get; }

    /// <summary>The child nodes of a logical node; empty for a leaf.</summary>
    public IReadOnlyList<ConditionNode> Children { get; }

    /// <summary>Whether the tree contains at least one leaf condition.</summary>
    public bool HasLeaves => Kind == ConditionNodeKind.Leaf || Children.Any(child => child.HasLeaves);

    /// <summary>All leaf conditions in tree order.</summary>
    public IEnumerable<ClassificationCondition> Leaves()
    {
        if (Kind == ConditionNodeKind.Leaf)
        {
            if (Condition is not null) yield return Condition;
            yield break;
        }

        foreach (var child in Children)
        {
            foreach (var condition in child.Leaves())
                yield return condition;
        }
    }

    /// <summary>Creates a logical <c>and</c> node.</summary>
    public static ConditionNode And(IReadOnlyList<ConditionNode> children) =>
        new(ConditionNodeKind.And, null, children);

    /// <summary>Creates a logical <c>or</c> node.</summary>
    public static ConditionNode Or(IReadOnlyList<ConditionNode> children) =>
        new(ConditionNodeKind.Or, null, children);

    /// <summary>Creates a leaf node.</summary>
    public static ConditionNode Leaf(ClassificationCondition condition) =>
        new(ConditionNodeKind.Leaf, condition ?? throw new ArgumentNullException(nameof(condition)), null);
}
