using System;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>
///     One leaf of a classification rule: an element property, a comparison operator and a value,
///     e.g. <c>Тип: Описание по классификатору = «Разрабатываемый грунт»</c>.
/// </summary>
public sealed class ClassificationCondition
{
    /// <summary>Creates a condition.</summary>
    /// <param name="rawField">The field path exactly as it appears in the report model.</param>
    /// <param name="field">The parsed field reference.</param>
    /// <param name="operator">The comparison operator.</param>
    /// <param name="value">The right-hand side.</param>
    public ClassificationCondition(
        string rawField,
        FieldReference field,
        ComparisonOperator @operator,
        ConditionValue value)
    {
        RawField = rawField ?? throw new ArgumentNullException(nameof(rawField));
        Field = field ?? throw new ArgumentNullException(nameof(field));
        Operator = @operator;
        Value = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The field path exactly as it appears in the report model.</summary>
    public string RawField { get; }

    /// <summary>The parsed field reference.</summary>
    public FieldReference Field { get; }

    /// <summary>The comparison operator.</summary>
    public ComparisonOperator Operator { get; }

    /// <summary>The right-hand side.</summary>
    public ConditionValue Value { get; }

    /// <summary>
    ///     Whether the condition can be evaluated at all. An unknown field or operator is reported
    ///     by the validator and this condition is skipped by the matcher.
    /// </summary>
    public bool IsEvaluable => Field.IsKnown && Operator != ComparisonOperator.Unknown;

    /// <summary>A readable condition, e.g. <c>Тип: Описание по классификатору = «Грунт»</c>.</summary>
    public string DisplayText =>
        Field.DisplayName + " " + ComparisonOperators.DisplayText(Operator) + " " + Value.DisplayText;
}
