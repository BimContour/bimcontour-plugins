using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Core.Planning;

namespace BimContour.Revit.SectionParameter.Core.Tests;

public sealed class FormPlanBuilderTests
{
    [Test]
    public async Task StoredFlags_AreRestored_CurrentNameWins()
    {
        var forms = new[]
        {
            new FormIdentity("key-1", "Форма A"),
            new FormIdentity("key-2", "Форма B")
        };
        var stored = new SectionParameterSettings("Секция", new[]
        {
            new FormAssignment("key-1", isIncluded: true),
            new FormAssignment("key-2", isIncluded: false)
        });

        var plan = FormPlanBuilder.Build(forms, stored);

        await Assert.That(plan.Count).IsEqualTo(2);
        await Assert.That(plan[0].Key).IsEqualTo("key-1");
        // The name comes from the document, not from the stored settings.
        await Assert.That(plan[0].Name).IsEqualTo("Форма A");
        await Assert.That(plan[0].IsIncluded).IsTrue();
        await Assert.That(plan[1].Key).IsEqualTo("key-2");
        await Assert.That(plan[1].Name).IsEqualTo("Форма B");
        await Assert.That(plan[1].IsIncluded).IsFalse();
    }

    [Test]
    public async Task RenamedForm_ShowsTheCurrentDocumentName()
    {
        var forms = new[] { new FormIdentity("key-1", "Секция 2") };
        var stored = new SectionParameterSettings("Секция", new[]
        {
            new FormAssignment("key-1", isIncluded: true)
        });

        var plan = FormPlanBuilder.Build(forms, stored);

        await Assert.That(plan[0].Name).IsEqualTo("Секция 2");
        await Assert.That(plan[0].IsIncluded).IsTrue();
    }

    [Test]
    public async Task NewForms_StartExcludedWithDocumentName()
    {
        var forms = new[] { new FormIdentity("key-1", "Форма A") };

        var plan = FormPlanBuilder.Build(forms, stored: null);

        await Assert.That(plan.Count).IsEqualTo(1);
        await Assert.That(plan[0].Name).IsEqualTo("Форма A");
        await Assert.That(plan[0].IsIncluded).IsFalse();
    }

    [Test]
    public async Task MissingForms_AreDropped()
    {
        var forms = new[] { new FormIdentity("key-1", "Форма A") };
        var stored = new SectionParameterSettings("Секция", new[]
        {
            new FormAssignment("key-1", isIncluded: true),
            new FormAssignment("deleted-key", isIncluded: true)
        });

        var plan = FormPlanBuilder.Build(forms, stored);

        await Assert.That(plan.Count).IsEqualTo(1);
        await Assert.That(plan[0].Key).IsEqualTo("key-1");
    }

    [Test]
    public async Task DuplicateStoredKeys_FirstWins()
    {
        var forms = new[] { new FormIdentity("key-1", "Форма A") };
        var stored = new SectionParameterSettings("Секция", new[]
        {
            new FormAssignment("key-1", isIncluded: true),
            new FormAssignment("key-1", isIncluded: false)
        });

        var plan = FormPlanBuilder.Build(forms, stored);

        await Assert.That(plan[0].IsIncluded).IsTrue();
    }

    [Test]
    public async Task NullForms_Throws()
    {
        await Assert.That(() => FormPlanBuilder.Build(null!, null)).Throws<ArgumentNullException>();
    }
}
