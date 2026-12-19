using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Core.Planning;

namespace BimContour.Revit.SectionParameter.Core.Tests;

public sealed class LowerFormSelectorTests
{
    [Test]
    public async Task SingleCandidate_IsSelected()
    {
        var candidates = new[] { new FormCandidate("Секция 1", 10.0) };

        var selected = LowerFormSelector.SelectLowest(candidates);

        await Assert.That(selected).IsEqualTo(0);
    }

    [Test]
    public async Task FormStartingLower_Wins()
    {
        var candidates = new[]
        {
            new FormCandidate("Секция 1", 12.0),
            new FormCandidate("Секция 2", 3.0)
        };

        var selected = LowerFormSelector.SelectLowest(candidates);

        await Assert.That(selected).IsEqualTo(1);
        await Assert.That(candidates[selected].Name).IsEqualTo("Секция 2");
    }

    [Test]
    public async Task FirstForm_Wins_WhenItStartsLower()
    {
        var candidates = new[]
        {
            new FormCandidate("Секция 1", 2.5),
            new FormCandidate("Секция 2", 8.0)
        };

        var selected = LowerFormSelector.SelectLowest(candidates);

        await Assert.That(selected).IsEqualTo(0);
    }

    [Test]
    public async Task LowestOfThree_Wins()
    {
        var candidates = new[]
        {
            new FormCandidate("Секция 1", 5.0),
            new FormCandidate("Секция 2", 1.0),
            new FormCandidate("Секция 3", 9.0)
        };

        var selected = LowerFormSelector.SelectLowest(candidates);

        await Assert.That(selected).IsEqualTo(1);
    }

    [Test]
    public async Task EqualElevations_FirstFormWins()
    {
        var candidates = new[]
        {
            new FormCandidate("Секция 1", 4.0),
            new FormCandidate("Секция 2", 4.0)
        };

        var selected = LowerFormSelector.SelectLowest(candidates);

        await Assert.That(selected).IsEqualTo(0);
    }

    [Test]
    public async Task EqualLowestElevations_FirstOfThemWins()
    {
        var candidates = new[]
        {
            new FormCandidate("Секция 1", 0.0),
            new FormCandidate("Секция 2", -2.0),
            new FormCandidate("Секция 3", -2.0)
        };

        var selected = LowerFormSelector.SelectLowest(candidates);

        await Assert.That(selected).IsEqualTo(1);
    }

    [Test]
    public async Task NegativeElevations_AreLower()
    {
        var candidates = new[]
        {
            new FormCandidate("Секция 1", 3.0),
            new FormCandidate("Подвал", -4.5)
        };

        var selected = LowerFormSelector.SelectLowest(candidates);

        await Assert.That(selected).IsEqualTo(1);
    }

    [Test]
    public async Task FormWithoutGeometry_NeverWins()
    {
        var candidates = new[]
        {
            new FormCandidate("Пустая форма", double.PositiveInfinity),
            new FormCandidate("Секция 1", 10.0)
        };

        var selected = LowerFormSelector.SelectLowest(candidates);

        await Assert.That(selected).IsEqualTo(1);
    }

    [Test]
    public async Task OnlyFormsWithoutGeometry_FirstWins()
    {
        var candidates = new[]
        {
            new FormCandidate("Пустая форма 1", double.PositiveInfinity),
            new FormCandidate("Пустая форма 2", double.PositiveInfinity)
        };

        var selected = LowerFormSelector.SelectLowest(candidates);

        await Assert.That(selected).IsEqualTo(0);
    }

    [Test]
    public async Task EmptyCandidates_Throws()
    {
        await Assert.That(() => LowerFormSelector.SelectLowest(Array.Empty<FormCandidate>())).Throws<ArgumentException>();
    }

    [Test]
    public async Task NullCandidates_Throws()
    {
        await Assert.That(() => LowerFormSelector.SelectLowest(null!)).Throws<ArgumentNullException>();
    }
}
