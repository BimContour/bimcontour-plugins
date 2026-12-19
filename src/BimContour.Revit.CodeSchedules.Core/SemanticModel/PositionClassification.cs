using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>
///     The classification rule of one report position: how the position is matched to Revit
///     elements. The rule may be expressed as a condition tree, as a flat property list, or only
///     as the method's parameter/category lists (older exports); <see cref="Conditions" /> is the
///     tree the matcher evaluates, and the flat list is kept for display and diagnostics.
/// </summary>
public sealed class PositionClassification
{
    private static readonly IReadOnlyList<string> NoValues = Array.Empty<string>();
    private static readonly IReadOnlyList<string> NoCategories = Array.Empty<string>();
    private static readonly IReadOnlyList<ClassificationCondition> NoProperties = Array.Empty<ClassificationCondition>();

    /// <summary>Creates a classification rule.</summary>
    public PositionClassification(
        ClassificationMethod method,
        string? parameter,
        FieldReference? field,
        IReadOnlyList<string>? values,
        IReadOnlyList<string>? categories,
        IReadOnlyList<ClassificationCondition>? properties,
        ConditionNode? conditions,
        string? note)
    {
        Method = method;
        Parameter = parameter;
        Field = field;
        Values = values ?? NoValues;
        Categories = categories ?? NoCategories;
        Properties = properties ?? NoProperties;
        Conditions = conditions;
        Note = note;
    }

    /// <summary>How the position is matched.</summary>
    public ClassificationMethod Method { get; }

    /// <summary>The classifier description parameter name for the first method.</summary>
    public string? Parameter { get; }

    /// <summary>The parsed classifier description field for the first method.</summary>
    public FieldReference? Field { get; }

    /// <summary>The classifier description values of the position.</summary>
    public IReadOnlyList<string> Values { get; }

    /// <summary>The Revit category names of a category position.</summary>
    public IReadOnlyList<string> Categories { get; }

    /// <summary>The flat property list from the export (the tree is authoritative).</summary>
    public IReadOnlyList<ClassificationCondition> Properties { get; }

    /// <summary>The condition tree, or <see langword="null" /> when the export has no conditions.</summary>
    public ConditionNode? Conditions { get; }

    /// <summary>The position's explanation from the report model.</summary>
    public string? Note { get; }

    /// <summary>Whether the rule has at least one usable leaf.</summary>
    public bool HasConditions =>
        (Conditions is not null && Conditions.HasLeaves) || Properties.Count > 0;

    /// <summary>
    ///     Whether the rule is empty. An empty rule must not match every element: the matrix and
    ///     specification treat it as «не классифицируется» and the validator reports it.
    /// </summary>
    public bool IsEmptyRule => !HasConditions;

    /// <summary>All leaf conditions of the tree, or the flat list when there is no tree.</summary>
    public IEnumerable<ClassificationCondition> AllConditions =>
        Conditions is not null && Conditions.HasLeaves ? Conditions.Leaves() : Properties;
}
