using System.Collections.Generic;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     Formats the classification rule for the model view: the tree with «И»/«ИЛИ» and parentheses,
///     the flat fallback, and the explicit empty-rule text.
/// </summary>
public sealed class ClassificationRuleTextTests
{
    [Test]
    public async Task Format_AndTree_JoinsWithAnd()
    {
        var classification = Classification(
            ConditionNode.And(new List<ConditionNode>
            {
                ConditionNode.Leaf(Condition("Category", ComparisonOperator.Equals, ConditionValue.FromString("Помещения"))),
                ConditionNode.Leaf(Condition("Pars.Demo_Назначение", ComparisonOperator.Equals, ConditionValue.FromString("Паркинг")))
            }));

        var text = ClassificationRuleText.Format(classification);

        await Assert.That(text).IsEqualTo("Категория = «Помещения» И Demo_Назначение = «Паркинг»");
    }

    [Test]
    public async Task Format_OrTree_AddsParentheses()
    {
        var classification = Classification(
            ConditionNode.Or(new List<ConditionNode>
            {
                ConditionNode.And(new List<ConditionNode>
                {
                    ConditionNode.Leaf(Condition("Pars.Demo_Описание", ComparisonOperator.Equals, ConditionValue.FromString("Внутренняя отсечка")))
                }),
                ConditionNode.And(new List<ConditionNode>
                {
                    ConditionNode.Leaf(Condition("Name", ComparisonOperator.Contains, ConditionValue.FromString("отсечка")))
                })
            }));

        var text = ClassificationRuleText.Format(classification);

        await Assert.That(text).IsEqualTo("(Demo_Описание = «Внутренняя отсечка» ИЛИ Имя содержит «отсечка»)");
    }

    [Test]
    public async Task Format_EmptyRule_IsExplicit()
    {
        var classification = Classification(ConditionNode.And(new List<ConditionNode>()));

        var text = ClassificationRuleText.Format(classification);

        await Assert.That(text).Contains("Пустое правило");
    }

    [Test]
    public async Task Format_FlatProperties_JoinWithAnd()
    {
        var properties = new List<ClassificationCondition>
        {
            Condition("Pars.Demo_Описание", ComparisonOperator.Equals, ConditionValue.FromString("x")),
            Condition("Pars.Demo_Описание", ComparisonOperator.Equals, ConditionValue.FromString("y"))
        };
        var classification = new PositionClassification(
            ClassificationMethod.Properties, null, null, null, null, properties, null, null);

        var text = ClassificationRuleText.Format(classification);

        await Assert.That(text).IsEqualTo("Demo_Описание = «x» И Demo_Описание = «y»");
    }

    [Test]
    public async Task Format_NoRule_IsExplicit()
    {
        var classification = new PositionClassification(
            ClassificationMethod.Properties, null, null, null, null, null, null, null);

        var text = ClassificationRuleText.Format(classification);

        await Assert.That(text).IsEqualTo("Пустое правило — статья не сопоставляется");
    }

    private static PositionClassification Classification(ConditionNode conditions) =>
        new(ClassificationMethod.Properties, null, null, null, null, null, conditions, null);

    private static ClassificationCondition Condition(
        string field,
        ComparisonOperator comparison,
        ConditionValue value) =>
        new(field, FieldReference.Parse(field), comparison, value);
}
