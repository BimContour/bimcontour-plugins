using BimContour.Revit.ParameterManager.Core.Pairing;

namespace BimContour.Revit.ParameterManager.Core.Tests;

public sealed class PairerTests
{
    [Test]
    public async Task SameElements_PairsEachWithItself()
    {
        var pairs = Pairer.SameElements(new long[] { 1, 2, 3 });

        await Assert.That(pairs.Count).IsEqualTo(3);
        await Assert.That(pairs[1].SourceElementId).IsEqualTo(2);
        await Assert.That(pairs[1].TargetElementId).IsEqualTo(2);
    }
}
