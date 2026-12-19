using BimContour.Revit.AssignerClass.Core.Ai;

namespace BimContour.Revit.AssignerClass.Core.Tests;

/// <summary>
///     The exclusion rules decide which element types never reach the AI: an excluded type receives the
///     stub code «999» instead of a classifier code. The rules run in a fixed priority order, so the
///     most specific reason wins and an already stubbed type is never reconsidered.
/// </summary>
public sealed class ElementExclusionRulesTests
{
    private const string WallCategoryKey = "OST_Walls";
    private const string WallCategoryDisplayName = "Стены";

    [Test]
    public async Task StubCode_IsTheExclusionMarker()
    {
        await Assert.That(ElementExclusionRules.StubCode).IsEqualTo("999");
        await Assert.That(ElementExclusionRules.StubCode).IsEqualTo(StubCodePlanner.DefaultCode);
    }

    [Test]
    public async Task Evaluate_OrdinaryWall_ReturnsNone()
    {
        var facts = Facts();

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.None);
    }

    [Test]
    public async Task Evaluate_TypeAlreadyCarryingStub_ReturnsAlreadyStub()
    {
        var facts = Facts(currentCode: "999");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.AlreadyStub);
    }

    [Test]
    public async Task Evaluate_StubCodeWithSpaces_ReturnsAlreadyStub()
    {
        var facts = Facts(currentCode: " 999 ");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.AlreadyStub);
    }

    [Test]
    public async Task Evaluate_AnotherCode_ReturnsNone()
    {
        var classifierCode = Facts(currentCode: "21.02.01");
        var longerNumber = Facts(currentCode: "9990");

        await Assert.That(ElementExclusionRules.Evaluate(classifierCode)).IsEqualTo(ElementExclusionReason.None);
        await Assert.That(ElementExclusionRules.Evaluate(longerNumber)).IsEqualTo(ElementExclusionReason.None);
    }

    [Test]
    public async Task Evaluate_RailingSupportCategory_ReturnsRailingSupport()
    {
        var facts = Facts(
            categoryKey: "OST_RailingSupport",
            categoryDisplayName: "Опоры",
            className: "FamilyInstance",
            familyName: "Ограждение",
            typeName: "Опоры ограждений");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.RailingSupport);
    }

    [Test]
    public async Task Evaluate_AlreadyStub_BeatsOpening()
    {
        var facts = Facts(typeName: "Проём прямоугольный", currentCode: "999");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.AlreadyStub);
    }

    [Test]
    public async Task Evaluate_AlreadyStub_BeatsRailingSupport()
    {
        var facts = Facts(categoryKey: "OST_RailingSupport", currentCode: "999");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.AlreadyStub);
    }

    [Test]
    public async Task Evaluate_RailingSupport_BeatsFinishBuildUp()
    {
        var facts = Facts(
            categoryKey: "OST_RailingSupport",
            className: "Wall",
            hasFinishingLayers: true);

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.RailingSupport);
    }

    [Test]
    public async Task Evaluate_FamilyNameWithOpening_ReturnsOpening()
    {
        var facts = Facts(
            categoryKey: "OST_Windows",
            className: "FamilyInstance",
            familyName: "231_Проем прямоугольный (Окно_Стена)",
            typeName: "Окно_Стена");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.Opening);
    }

    [Test]
    public async Task Evaluate_TypeNameWithOpening_ReturnsOpening()
    {
        var facts = Facts(className: "FamilyInstance", typeName: "Проём перегородки");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.Opening);
    }

    [Test]
    public async Task Evaluate_ElementNameWithOpening_ReturnsOpening()
    {
        var facts = Facts(className: "FamilyInstance", elementName: "Проём в стене");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.Opening);
    }

    [Test]
    public async Task Evaluate_MassOpeningCategory_ReturnsOpening()
    {
        var facts = Facts(categoryKey: "OST_MassOpening", className: "FamilyInstance");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.Opening);
    }

    [Test]
    public async Task Evaluate_OpeningNameInAnyCase_ReturnsOpening()
    {
        string[] names = ["Проём", "ПРОЁМ", "проем", "ПРОЕМ", "пРоЕм"];

        foreach (var name in names)
        {
            var facts = Facts(typeName: name);

            await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.Opening);
        }
    }

    [Test]
    public async Task Evaluate_Opening_BeatsFinishBuildUp()
    {
        var facts = Facts(className: "Wall", typeName: "Проём в стене", hasFinishingLayers: true);

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.Opening);
    }

    [Test]
    public async Task Evaluate_Opening_BeatsNoGeometry()
    {
        var facts = Facts(typeName: "Проём", hasLocation: false, hasBoundingBox: false);

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.Opening);
    }

    [Test]
    public async Task Evaluate_WithoutLocationAndBoundingBox_ReturnsNoGeometry()
    {
        var facts = Facts(hasLocation: false, hasBoundingBox: false);

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.NoGeometry);
    }

    [Test]
    public async Task Evaluate_WithLocationOnly_ReturnsNone()
    {
        var facts = Facts(hasLocation: true, hasBoundingBox: false);

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.None);
    }

    [Test]
    public async Task Evaluate_WithBoundingBoxOnly_ReturnsNone()
    {
        var facts = Facts(hasLocation: false, hasBoundingBox: true);

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.None);
    }

    [Test]
    public async Task Evaluate_NoGeometry_BeatsFinishBuildUp()
    {
        var facts = Facts(hasFinishingLayers: true, hasLocation: false, hasBoundingBox: false);

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.NoGeometry);
    }

    [Test]
    public async Task Evaluate_WallFloorCeilingFinishBuildUp_ReturnsFinishBuildUp()
    {
        string[] classNames = ["Wall", "Floor", "Ceiling"];

        foreach (var className in classNames)
        {
            var facts = Facts(className: className, hasFinishingLayers: true);

            await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.FinishBuildUp);
        }
    }

    [Test]
    public async Task Evaluate_FinishBuildUpWithStructuralLayer_ReturnsNone()
    {
        var facts = Facts(hasFinishingLayers: true, hasStructuralLayers: true);

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.None);
    }

    [Test]
    public async Task Evaluate_NameWithoutTheOpeningMarker_ReturnsNone()
    {
        var facts = Facts(className: "FamilyInstance", typeName: "Проекция балкона");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.None);
    }

    [Test]
    public async Task Evaluate_PanelAndRailingWithFinishLayers_ReturnNone()
    {
        string[] classNames = ["Panel", "Railing", "FamilyInstance"];

        foreach (var className in classNames)
        {
            var facts = Facts(className: className, hasFinishingLayers: true);

            await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.None);
        }
    }

    [Test]
    public async Task Evaluate_EmptyNames_ReturnNone()
    {
        var facts = Facts(familyName: "", typeName: "", elementName: "");

        await Assert.That(ElementExclusionRules.Evaluate(facts)).IsEqualTo(ElementExclusionReason.None);
    }

    [Test]
    public async Task Evaluate_NullFacts_Throws()
    {
        await Assert.That(() => ElementExclusionRules.Evaluate(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Describe_EveryReason_ReturnsExpectedLabel()
    {
        var expected = new Dictionary<ElementExclusionReason, string>
        {
            [ElementExclusionReason.None] = string.Empty,
            [ElementExclusionReason.AlreadyStub] = "уже 999",
            [ElementExclusionReason.RailingSupport] = "опора ограждения",
            [ElementExclusionReason.Opening] = "проём",
            [ElementExclusionReason.NoGeometry] = "нет геометрии или положения",
            [ElementExclusionReason.FinishBuildUp] = "отделка"
        };
        var reasons = Enum.GetValues<ElementExclusionReason>();

        await Assert.That(reasons.Length).IsEqualTo(expected.Count);

        foreach (var reason in reasons)
        {
            await Assert.That(ElementExclusionRules.Describe(reason)).IsEqualTo(expected[reason]);
        }
    }

    [Test]
    public async Task Facts_ExposeConstructorValues()
    {
        var facts = new ElementExclusionFacts(
            "OST_RailingSupport",
            "Опоры",
            "FamilyInstance",
            "Ограждение",
            "Опоры ограждений",
            "Опоры 1",
            "999",
            hasLocation: false,
            hasBoundingBox: false,
            hasFinishingLayers: true,
            hasStructuralLayers: false,
            thicknessMillimeters: 12.5);

        await Assert.That(facts.CategoryKey).IsEqualTo("OST_RailingSupport");
        await Assert.That(facts.CategoryDisplayName).IsEqualTo("Опоры");
        await Assert.That(facts.ClassName).IsEqualTo("FamilyInstance");
        await Assert.That(facts.FamilyName).IsEqualTo("Ограждение");
        await Assert.That(facts.TypeName).IsEqualTo("Опоры ограждений");
        await Assert.That(facts.ElementName).IsEqualTo("Опоры 1");
        await Assert.That(facts.CurrentCode).IsEqualTo("999");
        await Assert.That(facts.HasLocation).IsFalse();
        await Assert.That(facts.HasBoundingBox).IsFalse();
        await Assert.That(facts.HasFinishingLayers).IsTrue();
        await Assert.That(facts.HasStructuralLayers).IsFalse();
        await Assert.That(facts.ThicknessMillimeters).IsEqualTo(12.5);
    }

    [Test]
    public async Task Facts_NullCategoryKey_Throws()
    {
        await Assert.That(() => new ElementExclusionFacts(null!, "Стены", "Wall"))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Facts_NullCategoryDisplayName_Throws()
    {
        await Assert.That(() => new ElementExclusionFacts("OST_Walls", null!, "Wall"))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Facts_NullClassName_Throws()
    {
        await Assert.That(() => new ElementExclusionFacts("OST_Walls", "Стены", null!))
            .Throws<ArgumentNullException>();
    }

    private static ElementExclusionFacts Facts(
        string categoryKey = WallCategoryKey,
        string categoryDisplayName = WallCategoryDisplayName,
        string className = "Wall",
        string? familyName = null,
        string? typeName = null,
        string? elementName = null,
        string? currentCode = null,
        bool hasLocation = true,
        bool hasBoundingBox = true,
        bool hasFinishingLayers = false,
        bool hasStructuralLayers = false,
        double thicknessMillimeters = 200) =>
        new(
            categoryKey,
            categoryDisplayName,
            className,
            familyName,
            typeName,
            elementName,
            currentCode,
            hasLocation,
            hasBoundingBox,
            hasFinishingLayers,
            hasStructuralLayers,
            thicknessMillimeters);
}
