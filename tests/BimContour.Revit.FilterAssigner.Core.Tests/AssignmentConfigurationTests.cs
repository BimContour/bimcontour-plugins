using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Core.Tests;

public sealed class AssignmentConfigurationTests
{
    private static AssignmentConfiguration CreateConfiguration(
        IReadOnlyList<string>? excludedCategories = null,
        IReadOnlyList<AssignmentRule>? rules = null)
    {
        return new AssignmentConfiguration(
            "Assignment",
            AssignmentScope.AllInProject,
            ElementFilterDefinition.Empty,
            excludedCategories ?? Array.Empty<string>(),
            rules ?? new[] { new AssignmentRule("Марка", "A") });
    }

    [Test]
    public async Task Constructor_EmptyName_Throws()
    {
        await Assert.That(() => new AssignmentConfiguration(
                "   ",
                AssignmentScope.AllInProject,
                ElementFilterDefinition.Empty,
                Array.Empty<string>(),
                new[] { new AssignmentRule("Марка", "A") }))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Constructor_NoRules_Throws()
    {
        await Assert.That(() => CreateConfiguration(rules: Array.Empty<AssignmentRule>()))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Constructor_NullFilter_Throws()
    {
        await Assert.That(() => new AssignmentConfiguration(
                "Assignment",
                AssignmentScope.AllInProject,
                null!,
                Array.Empty<string>(),
                new[] { new AssignmentRule("Марка", "A") }))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Constructor_NullExcludedCategories_Throws()
    {
        await Assert.That(() => new AssignmentConfiguration(
                "Assignment",
                AssignmentScope.AllInProject,
                ElementFilterDefinition.Empty,
                null!,
                new[] { new AssignmentRule("Марка", "A") }))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Constructor_NullRules_Throws()
    {
        await Assert.That(() => new AssignmentConfiguration(
                "Assignment",
                AssignmentScope.AllInProject,
                ElementFilterDefinition.Empty,
                Array.Empty<string>(),
                null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Constructor_NullRuleEntry_Throws()
    {
        await Assert.That(() => CreateConfiguration(rules: new AssignmentRule[] { null! }))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Constructor_NullExcludedCategoryEntry_Throws()
    {
        await Assert.That(() => CreateConfiguration(excludedCategories: new string[] { null! }))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Constructor_CopiesInputCollections()
    {
        var excludedCategories = new List<string> { "OST_Grids" };
        var rules = new List<AssignmentRule> { new("Марка", "A") };

        var configuration = new AssignmentConfiguration(
            "Assignment",
            AssignmentScope.AllInProject,
            ElementFilterDefinition.Empty,
            excludedCategories,
            rules);

        excludedCategories.Add("OST_Levels");
        rules.Clear();

        await Assert.That(configuration.ExcludedCategories.Count).IsEqualTo(1);
        await Assert.That(configuration.Rules.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Clone_CreatesIndependentCollectionsAndRules()
    {
        var original = new AssignmentConfiguration(
            "Assignment",
            AssignmentScope.ActiveView,
            new ElementFilterDefinition(
                new[] { "OST_Walls" },
                new[] { new ParameterEqualityRule("Имя", "Стена") }),
            new[] { "OST_Grids" },
            new[] { new AssignmentRule("Марка", "A", TargetKind.Type) });

        var clone = original.Clone();

        await Assert.That(clone).IsNotSameReferenceAs(original);
        await Assert.That(clone.Filter).IsNotSameReferenceAs(original.Filter);
        await Assert.That(clone.ExcludedCategories).IsNotSameReferenceAs(original.ExcludedCategories);
        await Assert.That(clone.Rules).IsNotSameReferenceAs(original.Rules);
        await Assert.That(clone.Rules[0]).IsNotSameReferenceAs(original.Rules[0]);
        await Assert.That(clone.Name).IsEqualTo(original.Name);
        await Assert.That(clone.Scope).IsEqualTo(original.Scope);
        await Assert.That(clone.Rules[0].TargetKind).IsEqualTo(TargetKind.Type);
        await Assert.That(clone.Filter.Rules[0].ParameterName).IsEqualTo("Имя");
    }

    [Test]
    public async Task DefaultExcludedCategories_ContainsServiceCategories()
    {
        await Assert.That(AssignmentConfiguration.DefaultExcludedCategories)
            .IsEquivalentTo(new[] { "OST_RvtLinks", "OST_Grids", "OST_Levels", "OST_ImportObjectStyles" });
    }
}
