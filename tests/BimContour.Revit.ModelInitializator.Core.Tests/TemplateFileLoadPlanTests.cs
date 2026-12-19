using BimContour.Revit.ModelInitializator.Core.Library;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for aligning load decisions to template file elements.
/// </summary>
public sealed class TemplateFileLoadPlanTests
{
    [Test]
    public async Task Take_ReturnsDecisionOnce_ForMatchingNameAndKind()
    {
        var element = new TemplateFileElement("План 1", TemplateFileElementKind.View);
        var plan = new TemplateFileLoadPlan(new[]
        {
            new TemplateFileElementDecision(element, "План 1", overwrite: false)
        });

        await Assert.That(plan.Take("План 1", TemplateFileElementKind.View)).IsNotNull();
        await Assert.That(plan.Take("План 1", TemplateFileElementKind.View)).IsNull();
    }

    [Test]
    public async Task Take_MatchesNamesCaseInsensitively()
    {
        var element = new TemplateFileElement("Plan 1", TemplateFileElementKind.Template);
        var plan = new TemplateFileLoadPlan(new[]
        {
            new TemplateFileElementDecision(element, "Plan 1", overwrite: false)
        });

        var decision = plan.Take("plan 1", TemplateFileElementKind.Template);

        await Assert.That(decision).IsNotNull();
    }

    [Test]
    public async Task Take_DoesNotMatchAnotherKind()
    {
        var element = new TemplateFileElement("Ведомость", TemplateFileElementKind.Schedule);
        var plan = new TemplateFileLoadPlan(new[]
        {
            new TemplateFileElementDecision(element, "Ведомость", overwrite: false)
        });

        await Assert.That(plan.Take("Ведомость", TemplateFileElementKind.Template)).IsNull();
    }

    [Test]
    public async Task Overwrites_ListsOnlyOverwriteDecisions()
    {
        var plan = new TemplateFileLoadPlan(new[]
        {
            new TemplateFileElementDecision(new TemplateFileElement("А", TemplateFileElementKind.Template), "А", overwrite: true),
            new TemplateFileElementDecision(new TemplateFileElement("Б", TemplateFileElementKind.View), "Б", overwrite: false)
        });

        var overwrites = plan.Overwrites.ToList();

        await Assert.That(overwrites.Count).IsEqualTo(1);
        await Assert.That(overwrites[0].Element.Name).IsEqualTo("А");
    }

    [Test]
    public async Task Take_DuplicateNames_GetsDecisionsInFileOrder()
    {
        var plan = new TemplateFileLoadPlan(new[]
        {
            new TemplateFileElementDecision(new TemplateFileElement("Дубль", TemplateFileElementKind.Template), "Дубль", overwrite: false),
            new TemplateFileElementDecision(new TemplateFileElement("Дубль", TemplateFileElementKind.Template), "Дубль (2)", overwrite: false)
        });

        var first = plan.Take("Дубль", TemplateFileElementKind.Template);
        var second = plan.Take("Дубль", TemplateFileElementKind.Template);

        await Assert.That(first!.Name).IsEqualTo("Дубль");
        await Assert.That(second!.Name).IsEqualTo("Дубль (2)");
        await Assert.That(plan.Take("Дубль", TemplateFileElementKind.Template)).IsNull();
    }
}
