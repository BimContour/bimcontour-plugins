using System;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Services;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.CodeSchedules.Tests;

/// <summary>
///     Revit API tests for <see cref="CategoryResolver" />: the Russian table names resolve to
///     model categories, word order does not matter, and unknown names are reported unresolved.
/// </summary>
public sealed class CategoryResolverTests : RevitApiTest
{
    private readonly CategoryResolver _resolver = new();

    private Document _document = null!;

    [Before(Test)]
    public void OpenModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task Resolve_RussianName_ResolvesToWalls()
    {
        var resolution = _resolver.Resolve(_document, new[] { "Стены" });

        await Assert.That(resolution.UnresolvedNames).IsEmpty();
        await Assert.That(resolution.CategoryIds).Count().IsEqualTo(1);
        await Assert.That(resolution.CategoryIds[0])
            .IsEqualTo(BuiltInCategory.OST_Walls.ToCategory(_document)!.Id);
    }

    [Test]
    public async Task Resolve_EnglishInternalName_Resolves()
    {
        var resolution = _resolver.Resolve(_document, new[] { "Walls" });

        await Assert.That(resolution.UnresolvedNames).IsEmpty();
        await Assert.That(resolution.CategoryIds).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Resolve_ReorderedWords_Resolves()
    {
        // The session label with its words reversed matches only through the word-set index; the
        // label is read at runtime so the test does not depend on the Revit session language.
        var label = LabelUtils.GetLabelFor(BuiltInCategory.OST_StructuralColumns);
        var reversed = string.Join(" ", label.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Reverse());

        var resolution = _resolver.Resolve(_document, new[] { reversed });

        await Assert.That(resolution.UnresolvedNames).IsEmpty();
        await Assert.That(resolution.CategoryIds).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Resolve_UnknownName_IsReportedUnresolved()
    {
        var resolution = _resolver.Resolve(_document, new[] { "Несуществующая категория" });

        await Assert.That(resolution.UnresolvedNames).IsEquivalentTo(new[] { "Несуществующая категория" });
        await Assert.That(resolution.CategoryIds).IsEmpty();
    }

    [Test]
    public async Task Resolve_Vitrazhi_FallsBackToPanelsAndMullionsWithoutCurtainSystems()
    {
        var resolution = _resolver.Resolve(_document, new[] { "Витражи" });

        await Assert.That(resolution.UnresolvedNames).IsEmpty();
        var ids = resolution.IdsFor("Витражи");

        if (Category.GetCategory(_document, BuiltInCategory.OST_Curtain_Systems) is { } systems)
        {
            await Assert.That(resolution.IsFallback("Витражи")).IsFalse();
            await Assert.That(ids).IsEquivalentTo(new[] { systems.Id });
            return;
        }

        await Assert.That(resolution.IsFallback("Витражи")).IsTrue();
        await Assert.That(ids).IsEquivalentTo(new[]
        {
            BuiltInCategory.OST_CurtainWallPanels.ToCategory(_document)!.Id,
            BuiltInCategory.OST_CurtainWallMullions.ToCategory(_document)!.Id
        });
    }
}
