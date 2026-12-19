using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>How fully the required parameters of one element are filled.</summary>
public enum ElementFillStatus
{
    /// <summary>The article has no required parameters; there is nothing to fill.</summary>
    NoRequirements,

    /// <summary>None of the required parameters is filled.</summary>
    Empty,

    /// <summary>Some, but not all, required parameters are filled.</summary>
    Partial,

    /// <summary>Every required parameter is filled.</summary>
    Complete
}

/// <summary>One parameter value of an evaluated element, aligned with a specification column.</summary>
public sealed class EvaluatedElementParameter
{
    public EvaluatedElementParameter(string name, string displayValue, bool isFilled, bool exists)
    {
        Name = name ?? string.Empty;
        DisplayValue = displayValue ?? string.Empty;
        IsFilled = isFilled;
        Exists = exists;
    }

    /// <summary>The parameter name from the report model.</summary>
    public string Name { get; }

    /// <summary>The display value; empty when the parameter is missing or blank.</summary>
    public string DisplayValue { get; }

    /// <summary>Whether the parameter exists and carries a value.</summary>
    public bool IsFilled { get; }

    /// <summary>Whether the parameter exists on the element or its type.</summary>
    public bool Exists { get; }
}

/// <summary>
///     One element matched to a report position, with the values of the position's columns and the
///     fill status used by the specification table and the check view colours.
/// </summary>
public sealed class EvaluatedElement
{
    public EvaluatedElement(
        long elementId,
        string uniqueId,
        string category,
        string familyName,
        string typeName,
        string name,
        IReadOnlyList<EvaluatedElementParameter> values,
        ElementFillStatus status,
        int filledCount,
        int requiredCount,
        IReadOnlyList<string> missingParameters)
    {
        ElementId = elementId;
        UniqueId = uniqueId ?? string.Empty;
        Category = category ?? string.Empty;
        FamilyName = familyName ?? string.Empty;
        TypeName = typeName ?? string.Empty;
        Name = name ?? string.Empty;
        Values = values ?? Array.Empty<EvaluatedElementParameter>();
        Status = status;
        FilledCount = filledCount;
        RequiredCount = requiredCount;
        MissingParameters = missingParameters ?? Array.Empty<string>();
    }

    /// <summary>The element id as a 64-bit value (document-local).</summary>
    public long ElementId { get; }

    /// <summary>The element's unique id.</summary>
    public string UniqueId { get; }

    /// <summary>The element's category name in the Revit session language.</summary>
    public string Category { get; }

    /// <summary>The family name, or empty for elements without a family.</summary>
    public string FamilyName { get; }

    /// <summary>The type name, or empty for elements without a type.</summary>
    public string TypeName { get; }

    /// <summary>The element name.</summary>
    public string Name { get; }

    /// <summary>The values aligned with the position's specification columns.</summary>
    public IReadOnlyList<EvaluatedElementParameter> Values { get; }

    /// <summary>The fill status.</summary>
    public ElementFillStatus Status { get; }

    /// <summary>How many required parameters are filled.</summary>
    public int FilledCount { get; }

    /// <summary>How many parameters the position requires.</summary>
    public int RequiredCount { get; }

    /// <summary>The required parameters that are missing or blank.</summary>
    public IReadOnlyList<string> MissingParameters { get; }

    /// <summary>«Семейство: типоразмер», or the only name available.</summary>
    public string FamilyAndType => FamilyName.Length == 0
        ? TypeName
        : TypeName.Length == 0
            ? FamilyName
            : FamilyName + ": " + TypeName;
}

/// <summary>
///     The evaluation of one report position against the current document: the matched elements,
///     the category counts and the warnings produced by the rule evaluation. It is a plain data
///     object — no Revit objects cross to the UI thread.
/// </summary>
public sealed class PositionEvaluation
{
    public PositionEvaluation(
        ReportPosition position,
        IReadOnlyList<EvaluatedElement> elements,
        IReadOnlyDictionary<string, int> categoryCounts,
        IReadOnlyList<long> candidateElementIds,
        IReadOnlyList<string> warnings)
    {
        Position = position ?? throw new ArgumentNullException(nameof(position));
        Elements = elements ?? Array.Empty<EvaluatedElement>();
        CategoryCounts = categoryCounts ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        CandidateElementIds = candidateElementIds ?? Array.Empty<long>();
        Warnings = warnings ?? Array.Empty<string>();
    }

    /// <summary>The evaluated position.</summary>
    public ReportPosition Position { get; }

    /// <summary>The matched elements, sorted by category, family/type and id.</summary>
    public IReadOnlyList<EvaluatedElement> Elements { get; }

    /// <summary>The number of matched elements per category.</summary>
    public IReadOnlyDictionary<string, int> CategoryCounts { get; }

    /// <summary>The ids of every candidate element the rule was tested against.</summary>
    public IReadOnlyList<long> CandidateElementIds { get; }

    /// <summary>Evaluation warnings (an unknown condition, an empty rule, …).</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The number of matched elements.</summary>
    public int Total => Elements.Count;

    /// <summary>The number of elements with every required parameter filled.</summary>
    public int CompleteCount => Elements.Count(element => element.Status == ElementFillStatus.Complete);

    /// <summary>The number of elements with some required parameters filled.</summary>
    public int PartialCount => Elements.Count(element => element.Status == ElementFillStatus.Partial);

    /// <summary>The number of elements with no required parameter filled.</summary>
    public int EmptyCount => Elements.Count(element => element.Status == ElementFillStatus.Empty);

    /// <summary>The number of elements of an article without required parameters.</summary>
    public int NoRequirementsCount => Elements.Count(element => element.Status == ElementFillStatus.NoRequirements);
}

/// <summary>The counts of one position in the article matrix.</summary>
public sealed class PositionMatchCount
{
    public PositionMatchCount(
        ReportPosition position,
        IReadOnlyDictionary<string, int> categoryCounts,
        IReadOnlyList<string> warnings)
    {
        Position = position ?? throw new ArgumentNullException(nameof(position));
        CategoryCounts = categoryCounts ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Warnings = warnings ?? Array.Empty<string>();
    }

    /// <summary>The position.</summary>
    public ReportPosition Position { get; }

    /// <summary>The matched element count per category.</summary>
    public IReadOnlyDictionary<string, int> CategoryCounts { get; }

    /// <summary>Evaluation warnings of this position.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The total number of matched elements.</summary>
    public int Total => CategoryCounts.Values.Sum();
}

/// <summary>The result of matching every enabled position of a model against a document.</summary>
public sealed class ModelMatchResult
{
    public ModelMatchResult(
        IReadOnlyList<PositionMatchCount> positions,
        IReadOnlyList<string> categoryNames,
        IReadOnlyList<string> warnings)
    {
        Positions = positions ?? Array.Empty<PositionMatchCount>();
        CategoryNames = categoryNames ?? Array.Empty<string>();
        Warnings = warnings ?? Array.Empty<string>();
    }

    /// <summary>The counts of every enabled position, in model order.</summary>
    public IReadOnlyList<PositionMatchCount> Positions { get; }

    /// <summary>The categories that contain at least one matched element, sorted.</summary>
    public IReadOnlyList<string> CategoryNames { get; }

    /// <summary>Model and evaluation warnings.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The number of positions with at least one matched element.</summary>
    public int MatchedPositions => Positions.Count(position => position.Total > 0);
}
