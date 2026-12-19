using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Core.Planning;

namespace BimContour.Revit.SectionParameter.Core.Tests;

public sealed class CheckViewPlanBuilderTests
{
    [Test]
    public async Task OnlyIncludedForms_BecomeRows()
    {
        var forms = new[]
        {
            new FormPlanRow("key-1", "Форма A", isIncluded: false),
            new FormPlanRow("key-2", "Форма B", isIncluded: true),
            new FormPlanRow("key-3", "Форма C", isIncluded: true)
        };

        var plan = CheckViewPlanBuilder.Build(forms);

        await Assert.That(plan.Count).IsEqualTo(2);
        await Assert.That(plan[0].Key).IsEqualTo("key-2");
        await Assert.That(plan[1].Key).IsEqualTo("key-3");
    }

    [Test]
    public async Task ViewName_IsSanitizedFormName()
    {
        await Assert.That(CheckViewPlanBuilder.ViewNameFor("Форма A")).IsEqualTo("Форма A");
    }

    [Test]
    public async Task ViewName_ProhibitedCharacters_AreReplaced()
    {
        await Assert.That(CheckViewPlanBuilder.ViewNameFor("Форма: A <1>")).IsEqualTo("Форма A 1");
    }

    [Test]
    public async Task TemplateName_IsViewNameWithPrefix()
    {
        await Assert.That(CheckViewPlanBuilder.TemplateNameFor("Форма A")).IsEqualTo("Шаблон Форма A");
    }

    [Test]
    public async Task Rows_CarryTemplateNamesAndFilterValues()
    {
        var forms = new[]
        {
            new FormPlanRow("key-1", "Подвал", isIncluded: true),
            new FormPlanRow("key-2", "Секция 1", isIncluded: true)
        };

        var plan = CheckViewPlanBuilder.Build(forms);

        await Assert.That(plan[0].ViewName).IsEqualTo("Подвал");
        await Assert.That(plan[0].TemplateName).IsEqualTo("Шаблон Подвал");
        await Assert.That(plan[0].FilterValue).IsEqualTo("Подвал");
        await Assert.That(plan[1].ViewName).IsEqualTo("Секция 1");
        await Assert.That(plan[1].TemplateName).IsEqualTo("Шаблон Секция 1");
    }

    [Test]
    public async Task DuplicateNames_GetNumberedSuffixes()
    {
        var forms = new[]
        {
            new FormPlanRow("key-1", "Секция", isIncluded: true),
            new FormPlanRow("key-2", "Секция", isIncluded: true),
            new FormPlanRow("key-3", "Секция", isIncluded: true)
        };

        var plan = CheckViewPlanBuilder.Build(forms);

        await Assert.That(plan[0].ViewName).IsEqualTo("Секция");
        await Assert.That(plan[1].ViewName).IsEqualTo("Секция (2)");
        await Assert.That(plan[2].ViewName).IsEqualTo("Секция (3)");
        await Assert.That(plan[1].TemplateName).IsEqualTo("Шаблон Секция (2)");
    }

    [Test]
    public async Task FormNamedLikeSuffixedView_DoesNotCollide()
    {
        // «Секция (2)» is itself a form name: the third «Секция» must skip the taken suffix.
        var forms = new[]
        {
            new FormPlanRow("key-1", "Секция", isIncluded: true),
            new FormPlanRow("key-2", "Секция (2)", isIncluded: true),
            new FormPlanRow("key-3", "Секция", isIncluded: true)
        };

        var plan = CheckViewPlanBuilder.Build(forms);

        await Assert.That(plan[0].ViewName).IsEqualTo("Секция");
        await Assert.That(plan[1].ViewName).IsEqualTo("Секция (2)");
        await Assert.That(plan[2].ViewName).IsEqualTo("Секция (3)");
    }

    [Test]
    public async Task DuplicateNames_ComparisonIsCaseInsensitive()
    {
        var forms = new[]
        {
            new FormPlanRow("key-1", "Секция", isIncluded: true),
            new FormPlanRow("key-2", "секция", isIncluded: true)
        };

        var plan = CheckViewPlanBuilder.Build(forms);

        await Assert.That(plan[0].ViewName).IsEqualTo("Секция");
        await Assert.That(plan[1].ViewName).IsEqualTo("секция (2)");
    }

    [Test]
    public async Task FormsWithEmptyNames_AreSkipped()
    {
        var forms = new[]
        {
            new FormPlanRow("key-1", string.Empty, isIncluded: true),
            new FormPlanRow("key-2", "  ", isIncluded: true),
            new FormPlanRow("key-3", "Секция", isIncluded: true)
        };

        var plan = CheckViewPlanBuilder.Build(forms);

        await Assert.That(plan.Count).IsEqualTo(1);
        await Assert.That(plan[0].Key).IsEqualTo("key-3");
    }

    [Test]
    public async Task AllFormsExcluded_EmptyPlan()
    {
        var forms = new[]
        {
            new FormPlanRow("key-1", "Секция A", isIncluded: false),
            new FormPlanRow("key-2", "Секция B", isIncluded: false)
        };

        var plan = CheckViewPlanBuilder.Build(forms);

        await Assert.That(plan.Count).IsEqualTo(0);
    }

    [Test]
    public async Task NullForms_Throws()
    {
        await Assert.That(() => CheckViewPlanBuilder.Build(null!)).Throws<ArgumentNullException>();
    }
}
