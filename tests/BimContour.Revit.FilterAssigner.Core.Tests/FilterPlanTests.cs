using BimContour.Revit.FilterAssigner.Core.Filtering;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Core.Tests;

public sealed class FilterPlanTests
{
    [Test]
    public async Task RealParameter_IsNotPseudo()
    {
        var plan = FilterPlan.Plan(new[] { new ParameterEqualityRule("Марка", "A") });

        await Assert.That(plan[0].IsPseudo).IsFalse();
    }

    [Test]
    public async Task EnglishPseudoName_IsPseudo()
    {
        var plan = FilterPlan.Plan(new[] { new ParameterEqualityRule("BottomZ", "0") });

        await Assert.That(plan[0].IsPseudo).IsTrue();
    }

    [Test]
    public async Task RussianPseudoAlias_IsPseudoCaseInsensitively()
    {
        var plan = FilterPlan.Plan(new[] { new ParameterEqualityRule("иМя", "Стена") });

        await Assert.That(plan[0].IsPseudo).IsTrue();
    }

    [Test]
    public async Task TextOperators_FormTextGroup()
    {
        var plan = FilterPlan.Plan(new[]
        {
            new ParameterEqualityRule("Марка", "A", ParameterRuleOperator.Equals),
            new ParameterEqualityRule("Марка", "A", ParameterRuleOperator.NotEquals),
            new ParameterEqualityRule("Марка", "A", ParameterRuleOperator.Contains),
            new ParameterEqualityRule("Марка", "A", ParameterRuleOperator.NotContains)
        });

        await Assert.That(plan.Count).IsEqualTo(4);
        await Assert.That(plan.All(rule => rule.OperatorGroup == RuleOperatorGroup.Text)).IsTrue();
        await Assert.That(plan.Take(2).All(rule => rule.SupportsNumericComparison)).IsTrue();
        await Assert.That(plan.Skip(2).All(rule => !rule.SupportsNumericComparison)).IsTrue();
    }

    [Test]
    public async Task NumericOperators_FormNumericGroup()
    {
        var plan = FilterPlan.Plan(new[]
        {
            new ParameterEqualityRule("BottomZ", "0", ParameterRuleOperator.Greater),
            new ParameterEqualityRule("BottomZ", "0", ParameterRuleOperator.Less),
            new ParameterEqualityRule("BottomZ", "0", ParameterRuleOperator.GreaterOrEqual),
            new ParameterEqualityRule("BottomZ", "0", ParameterRuleOperator.LessOrEqual)
        });

        await Assert.That(plan.Count).IsEqualTo(4);
        await Assert.That(plan.All(rule => rule.OperatorGroup == RuleOperatorGroup.Numeric)).IsTrue();
        await Assert.That(plan.All(rule => rule.SupportsNumericComparison)).IsTrue();
    }

    [Test]
    public async Task PresenceOperator_FormsItsOwnGroupAndNeverComparesNumbers()
    {
        var plan = FilterPlan.Plan(new[]
        {
            new ParameterEqualityRule("Demo_Назначение", string.Empty, ParameterRuleOperator.Exists)
        });

        await Assert.That(plan[0].OperatorGroup).IsEqualTo(RuleOperatorGroup.Presence);
        await Assert.That(plan[0].SupportsNumericComparison).IsFalse();
        await Assert.That(plan[0].IsPseudo).IsFalse();
    }

    [Test]
    public async Task NormalizeParameterName_ConvertsAliasesToCanonicalNames()
    {
        await Assert.That(FilterPlan.NormalizeParameterName("ИМЯ")).IsEqualTo("Name");
        await Assert.That(FilterPlan.NormalizeParameterName("низ z")).IsEqualTo("BottomZ");
        await Assert.That(FilterPlan.NormalizeParameterName("TypeID")).IsEqualTo("TypeID");
        await Assert.That(FilterPlan.NormalizeParameterName("Марка")).IsEqualTo("Марка");
        await Assert.That(FilterPlan.NormalizeParameterName(null)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Plan_KeepsRuleOrderAndReferences()
    {
        var first = new ParameterEqualityRule("Имя", "Стена");
        var second = new ParameterEqualityRule("Марка", "A");

        var plan = FilterPlan.Plan(new[] { first, second });

        await Assert.That(plan.Count).IsEqualTo(2);
        await Assert.That(ReferenceEquals(plan[0].Rule, first)).IsTrue();
        await Assert.That(ReferenceEquals(plan[1].Rule, second)).IsTrue();
    }

    [Test]
    public async Task EmptyRules_ProduceEmptyPlan()
    {
        var plan = FilterPlan.Plan(Array.Empty<ParameterEqualityRule>());

        await Assert.That(plan.Count).IsEqualTo(0);
    }

    [Test]
    public async Task NullRules_Throw()
    {
        await Assert.That(() => FilterPlan.Plan(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task NullRuleEntry_Throws()
    {
        await Assert.That(() => FilterPlan.Plan(new ParameterEqualityRule[] { null! }))
            .Throws<ArgumentException>();
    }
}
