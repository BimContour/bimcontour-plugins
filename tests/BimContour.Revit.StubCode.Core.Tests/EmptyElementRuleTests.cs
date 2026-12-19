using BimContour.Revit.StubCode.Core.Definitions;

namespace BimContour.Revit.StubCode.Core.Tests;

/// <summary>The stub-code rule: an element that cannot be shown in a 3D view gets the code.</summary>
public sealed class EmptyElementRuleTests
{
    [Test]
    public async Task ViewSpecificElement_IsNotVisibleIn3D()
    {
        // A 2D annotation lives only in its owner view: a 3D view has nothing to show.
        await Assert.That(EmptyElementRule.Evaluate(isViewSpecific: true, hasModelBoundingBox: true))
            .IsEqualTo(EmptyElementReason.NotVisibleIn3D);
        await Assert.That(EmptyElementRule.Evaluate(isViewSpecific: true, hasModelBoundingBox: false))
            .IsEqualTo(EmptyElementReason.NotVisibleIn3D);
    }

    [Test]
    public async Task ModelElementWithoutBoundingBox_IsNotVisibleIn3D()
    {
        // Revit navigates to an element by its box: without one there is nothing to frame.
        await Assert.That(EmptyElementRule.Evaluate(isViewSpecific: false, hasModelBoundingBox: false))
            .IsEqualTo(EmptyElementReason.NotVisibleIn3D);
    }

    [Test]
    public async Task ModelElementWithBoundingBox_IsVisibleIn3D()
    {
        await Assert.That(EmptyElementRule.Evaluate(isViewSpecific: false, hasModelBoundingBox: true)).IsNull();
    }
}
