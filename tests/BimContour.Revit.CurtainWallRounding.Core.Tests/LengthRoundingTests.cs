using BimContour.Revit.CurtainWallRounding.Core.Rounding;

namespace BimContour.Revit.CurtainWallRounding.Core.Tests;

/// <summary>Rounding a length to a multiple of five millimetres.</summary>
public sealed class LengthRoundingTests
{
    [Test]
    [Arguments(528.94486, RoundingDirection.Nearest, 530d)]
    [Arguments(751.03757, RoundingDirection.Nearest, 750d)]
    [Arguments(689.01625, RoundingDirection.Nearest, 690d)]
    [Arguments(1443.75117, RoundingDirection.Nearest, 1445d)]
    [Arguments(892.5, RoundingDirection.Nearest, 895d)]
    [Arguments(528.94486, RoundingDirection.Up, 530d)]
    [Arguments(528.94486, RoundingDirection.Down, 525d)]
    [Arguments(751.03757, RoundingDirection.Up, 755d)]
    [Arguments(751.03757, RoundingDirection.Down, 750d)]
    public async Task Round_ReturnsTheExpectedMultipleOfFive(double length, RoundingDirection direction, double expected)
    {
        await Assert.That(LengthRounding.Round(length, direction)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(895d)]
    [Arguments(530d)]
    [Arguments(0d)]
    public async Task Round_ExactMultiple_IsReturnedUnchanged(double length)
    {
        await Assert.That(LengthRounding.Round(length, RoundingDirection.Nearest)).IsEqualTo(length);
        await Assert.That(LengthRounding.Round(length, RoundingDirection.Up)).IsEqualTo(length);
        await Assert.That(LengthRounding.Round(length, RoundingDirection.Down)).IsEqualTo(length);
    }

    [Test]
    public async Task Round_FloatingPointNoiseAroundMultiple_IsTreatedAsExact()
    {
        await Assert.That(LengthRounding.Round(895.000000000004, RoundingDirection.Nearest)).IsEqualTo(895d);
        await Assert.That(LengthRounding.Round(894.999999999996, RoundingDirection.Up)).IsEqualTo(895d);
        await Assert.That(LengthRounding.Round(895.0004, RoundingDirection.Up)).IsEqualTo(895d);
    }

    [Test]
    public async Task Round_JustAboveOrBelowMultiple_GoesToTheRequestedSide()
    {
        await Assert.That(LengthRounding.Round(895.002, RoundingDirection.Up)).IsEqualTo(900d);
        await Assert.That(LengthRounding.Round(895.002, RoundingDirection.Down)).IsEqualTo(895d);
        await Assert.That(LengthRounding.Round(894.998, RoundingDirection.Down)).IsEqualTo(890d);
        await Assert.That(LengthRounding.Round(894.998, RoundingDirection.Up)).IsEqualTo(895d);
    }

    [Test]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    [Arguments(double.NegativeInfinity)]
    [Arguments(-0.1)]
    public async Task Round_InvalidLength_Throws(double length)
    {
        await Assert.That(() => LengthRounding.Round(length, RoundingDirection.Nearest))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Round_UnknownDirection_Throws()
    {
        await Assert.That(() => LengthRounding.Round(12d, (RoundingDirection)99))
            .Throws<ArgumentOutOfRangeException>();
    }
}
