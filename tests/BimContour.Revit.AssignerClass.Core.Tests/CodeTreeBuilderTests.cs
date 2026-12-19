using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Tree;
using BimContour.Revit.AssignerClass.Core.Uniformat;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class CodeTreeBuilderTests
{
    private static readonly UniformatCatalog Catalog = UniformatCatalog.Load();

    [Test]
    public async Task NestedCode_BuildsOneNodePerSegment()
    {
        var tree = CodeTreeBuilder.Build([new CodeEntry("21.02.01", "Лестницы")]);

        await Assert.That(tree.Roots.Count).IsEqualTo(1);

        var first = tree.Roots[0];
        await Assert.That(first.Code).IsEqualTo("21");
        await Assert.That(first.Title).IsNull();
        await Assert.That(first.HasOwnValue).IsFalse();
        await Assert.That(first.Children.Count).IsEqualTo(1);

        var second = first.Children[0];
        await Assert.That(second.Code).IsEqualTo("21.02");
        await Assert.That(second.Title).IsNull();
        await Assert.That(second.HasOwnValue).IsFalse();
        await Assert.That(second.Children.Count).IsEqualTo(1);

        var third = second.Children[0];
        await Assert.That(third.Code).IsEqualTo("21.02.01");
        await Assert.That(third.Title).IsEqualTo("Лестницы");
        await Assert.That(third.HasOwnValue).IsTrue();
        await Assert.That(third.Children.Count).IsEqualTo(0);
    }

    [Test]
    public async Task SharedIntermediateNode_JoinsSiblings()
    {
        var tree = CodeTreeBuilder.Build([
            new CodeEntry("21.02.01", "Лестницы"),
            new CodeEntry("21.02.02", "Пандусы")
        ]);

        var intermediate = tree.Roots[0].Children[0];
        await Assert.That(intermediate.Code).IsEqualTo("21.02");
        await Assert.That(intermediate.Title).IsNull();
        await Assert.That(intermediate.Children.Count).IsEqualTo(2);
        await Assert.That(intermediate.Children[0].Code).IsEqualTo("21.02.01");
        await Assert.That(intermediate.Children[1].Code).IsEqualTo("21.02.02");
    }

    [Test]
    public async Task NumericSegments_AreOrderedNaturally()
    {
        var tree = CodeTreeBuilder.Build([
            new CodeEntry("10"),
            new CodeEntry("2"),
            new CodeEntry("1")
        ]);

        await Assert.That(tree.Roots[0].Code).IsEqualTo("1");
        await Assert.That(tree.Roots[1].Code).IsEqualTo("2");
        await Assert.That(tree.Roots[2].Code).IsEqualTo("10");
    }

    [Test]
    public async Task DuplicateCode_ThrowsWithCodeInMessage()
    {
        await Assert.That(() => CodeTreeBuilder.Build([
                new CodeEntry("21.02.01", "Лестницы"),
                new CodeEntry("21.02.01", "Повтор")
            ]))
            .Throws<FormatException>()
            .WithMessageContaining("21.02.01");
    }

    [Test]
    public async Task EmptyCode_ThrowsFormatException()
    {
        await Assert.That(() => CodeTreeBuilder.Build([new CodeEntry("   ")]))
            .Throws<FormatException>();
    }

    [Test]
    public async Task NullEntries_ThrowsArgumentNullException()
    {
        await Assert.That(() => CodeTreeBuilder.Build(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task NestedNumericSegments_AreOrderedNaturally()
    {
        var tree = CodeTreeBuilder.Build([
            new CodeEntry("1.10"),
            new CodeEntry("1.2"),
            new CodeEntry("1")
        ]);

        await Assert.That(tree.Roots.Count).IsEqualTo(1);

        var children = tree.Roots[0].Children;
        await Assert.That(children.Count).IsEqualTo(2);
        await Assert.That(children[0].Code).IsEqualTo("1.2");
        await Assert.That(children[1].Code).IsEqualTo("1.10");
    }

    [Test]
    public async Task NodeCanBeLeafAndParentAtOnce()
    {
        var tree = CodeTreeBuilder.Build([
            new CodeEntry("21", "Раздел"),
            new CodeEntry("21.02", "Подраздел")
        ]);

        await Assert.That(tree.Roots[0].Code).IsEqualTo("21");
        await Assert.That(tree.Roots[0].Title).IsEqualTo("Раздел");
        await Assert.That(tree.Roots[0].HasOwnValue).IsTrue();
        await Assert.That(tree.Roots[0].Children.Count).IsEqualTo(1);
        await Assert.That(tree.Roots[0].Children[0].Code).IsEqualTo("21.02");
        await Assert.That(tree.Roots[0].Children[0].Title).IsEqualTo("Подраздел");
        await Assert.That(tree.Roots[0].Children[0].HasOwnValue).IsTrue();
    }

    [Test]
    public async Task EmptySegment_ThrowsWithCodeInMessage()
    {
        await Assert.That(() => CodeTreeBuilder.Build([new CodeEntry("21..02")]))
            .Throws<FormatException>()
            .WithMessageContaining("21..02");
    }

    [Test]
    public async Task NullEntry_ThrowsFormatException()
    {
        await Assert.That(() => CodeTreeBuilder.Build([null!])).Throws<FormatException>();
    }

    [Test]
    public async Task MoreThanThirtyTwoSegments_ThrowsWithCodeInMessage()
    {
        var code = string.Join(".", Enumerable.Range(1, 33));

        await Assert.That(() => CodeTreeBuilder.Build([new CodeEntry(code)]))
            .Throws<FormatException>()
            .WithMessageContaining(code);
    }

    [Test]
    public async Task UniformatCodes_ShareCatalogBranch()
    {
        var tree = CodeTreeBuilder.Build([
            new CodeEntry("B2010"),
            new CodeEntry("B2020")
        ], Catalog);

        await Assert.That(tree.Roots.Count).IsEqualTo(1);

        var shell = tree.Roots[0];
        await Assert.That(shell.Code).IsEqualTo("B");
        await Assert.That(shell.Title).IsEqualTo("Shell");
        await Assert.That(shell.Children.Count).IsEqualTo(1);

        var enclosure = shell.Children[0];
        await Assert.That(enclosure.Code).IsEqualTo("B20");
        await Assert.That(enclosure.Title).IsEqualTo("Exterior Enclosure");
        await Assert.That(enclosure.Children.Count).IsEqualTo(2);
        await Assert.That(enclosure.Children[0].Code).IsEqualTo("B2010");
        await Assert.That(enclosure.Children[0].Title).IsEqualTo("Exterior Walls");
        await Assert.That(enclosure.Children[1].Code).IsEqualTo("B2020");
        await Assert.That(enclosure.Children[1].Title).IsEqualTo("Exterior Windows");
    }

    [Test]
    public async Task LevelFourCode_BuildsFourLevels()
    {
        var tree = CodeTreeBuilder.Build([new CodeEntry("B201001")], Catalog);

        var level1 = tree.Roots[0];
        await Assert.That(level1.Code).IsEqualTo("B");
        await Assert.That(level1.HasOwnValue).IsFalse();

        var level2 = level1.Children[0];
        await Assert.That(level2.Code).IsEqualTo("B20");
        await Assert.That(level2.HasOwnValue).IsFalse();

        var level3 = level2.Children[0];
        await Assert.That(level3.Code).IsEqualTo("B2010");
        await Assert.That(level3.HasOwnValue).IsFalse();

        var level4 = level3.Children[0];
        await Assert.That(level4.Code).IsEqualTo("B201001");
        await Assert.That(level4.Title).IsNull();
        await Assert.That(level4.HasOwnValue).IsTrue();
        await Assert.That(level4.Children.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PrefixThatIsAlsoAnEntry_GetsItsOwnCheckbox()
    {
        // «B2010» is an entry of the set and a prefix of «B201001»: the merged branch node keeps
        // the value flag of the shorter code.
        var tree = CodeTreeBuilder.Build([
            new CodeEntry("B201001"),
            new CodeEntry("B2010")
        ], Catalog);

        var level1 = tree.Roots[0];
        await Assert.That(level1.Code).IsEqualTo("B");
        await Assert.That(level1.HasOwnValue).IsFalse();

        var level2 = level1.Children[0];
        await Assert.That(level2.Code).IsEqualTo("B20");
        await Assert.That(level2.HasOwnValue).IsFalse();

        var level3 = level2.Children[0];
        await Assert.That(level3.Code).IsEqualTo("B2010");
        await Assert.That(level3.HasOwnValue).IsTrue();
        await Assert.That(level3.Children.Count).IsEqualTo(1);

        var level4 = level3.Children[0];
        await Assert.That(level4.Code).IsEqualTo("B201001");
        await Assert.That(level4.HasOwnValue).IsTrue();
    }

    [Test]
    public async Task NonCatalogCode_UsesCharacterPrefixes()
    {
        var tree = CodeTreeBuilder.Build([new CodeEntry("XYZ")], Catalog);

        var x = tree.Roots[0];
        await Assert.That(x.Code).IsEqualTo("X");
        await Assert.That(x.Title).IsNull();
        await Assert.That(x.HasOwnValue).IsFalse();

        var xy = x.Children[0];
        await Assert.That(xy.Code).IsEqualTo("XY");
        await Assert.That(xy.Title).IsNull();
        await Assert.That(xy.HasOwnValue).IsFalse();

        var xyz = xy.Children[0];
        await Assert.That(xyz.Code).IsEqualTo("XYZ");
        await Assert.That(xyz.Title).IsNull();
        await Assert.That(xyz.HasOwnValue).IsTrue();
        await Assert.That(xyz.Children.Count).IsEqualTo(0);
    }

    [Test]
    public async Task DottedCode_WithCatalog_KeepsSegmentHierarchy()
    {
        var tree = CodeTreeBuilder.Build([new CodeEntry("21.02.01", "Лестницы")], Catalog);

        await Assert.That(tree.Roots.Count).IsEqualTo(1);

        var first = tree.Roots[0];
        await Assert.That(first.Code).IsEqualTo("21");
        await Assert.That(first.Title).IsNull();
        await Assert.That(first.Children.Count).IsEqualTo(1);

        var second = first.Children[0];
        await Assert.That(second.Code).IsEqualTo("21.02");
        await Assert.That(second.Title).IsNull();
        await Assert.That(second.Children.Count).IsEqualTo(1);

        var third = second.Children[0];
        await Assert.That(third.Code).IsEqualTo("21.02.01");
        await Assert.That(third.Title).IsEqualTo("Лестницы");
    }

    [Test]
    public async Task DotlessCodes_WithoutCatalog_StayFlat()
    {
        var tree = CodeTreeBuilder.Build([
            new CodeEntry("B2010"),
            new CodeEntry("B2020")
        ], catalog: null);

        await Assert.That(tree.Roots.Count).IsEqualTo(2);
        await Assert.That(tree.Roots[0].Code).IsEqualTo("B2010");
        await Assert.That(tree.Roots[0].Children.Count).IsEqualTo(0);
        await Assert.That(tree.Roots[1].Code).IsEqualTo("B2020");
    }

    [Test]
    public async Task DotlessCodes_WithEmptyCatalog_StayFlat()
    {
        var emptyCatalog = new UniformatCatalog(Array.Empty<CodeEntry>());

        var tree = CodeTreeBuilder.Build([
            new CodeEntry("B2010"),
            new CodeEntry("B2020")
        ], emptyCatalog);

        await Assert.That(tree.Roots.Count).IsEqualTo(2);
        await Assert.That(tree.Roots[0].Code).IsEqualTo("B2010");
        await Assert.That(tree.Roots[1].Code).IsEqualTo("B2020");
    }

    [Test]
    public async Task DuplicateDotlessCode_WithCatalog_ThrowsWithCodeInMessage()
    {
        await Assert.That(() => CodeTreeBuilder.Build([
                new CodeEntry("B2010"),
                new CodeEntry("B2010")
            ], Catalog))
            .Throws<FormatException>()
            .WithMessageContaining("B2010");
    }
}
