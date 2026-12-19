using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Export;
using BimContour.Revit.AssignerClass.Core.Tree;
using BimContour.Revit.AssignerClass.Core.Uniformat;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class RevitClassifierFileTests
{
    private static readonly UniformatCatalog Catalog = UniformatCatalog.Load();

    [Test]
    public async Task DottedCodes_WriteParentsBeforeChildren()
    {
        var tree = CodeTreeBuilder.Build([
            new CodeEntry("21.02.02", "Пандусы"),
            new CodeEntry("21.02.01", "Лестницы")
        ]);

        var lines = RevitClassifierFile.BuildLines(tree);

        await Assert.That(lines.Count).IsEqualTo(5);
        await Assert.That(lines[0]).IsEqualTo("999\tНе рассчитывается\t1\t");
        await Assert.That(lines[1]).IsEqualTo("21\t\t1\t");
        await Assert.That(lines[2]).IsEqualTo("21.02\t\t2\t");
        await Assert.That(lines[3]).IsEqualTo("21.02.01\tЛестницы\t3\t");
        await Assert.That(lines[4]).IsEqualTo("21.02.02\tПандусы\t3\t");
    }

    [Test]
    public async Task EveryLine_HasFourColumnsWithEmptyCategory()
    {
        var tree = CodeTreeBuilder.Build([new CodeEntry("21.02.01", "Лестницы")]);

        foreach (var line in RevitClassifierFile.BuildLines(tree))
        {
            var columns = line.Split('\t');
            await Assert.That(columns.Length).IsEqualTo(4);
            await Assert.That(columns[3]).IsEqualTo(string.Empty);
        }
    }

    [Test]
    public async Task TitleWithTab_DoesNotSplitTheRecord()
    {
        var tree = CodeTreeBuilder.Build([new CodeEntry("21.02.01", "Лестницы\tи пандусы")]);

        var line = RevitClassifierFile.BuildLines(tree)[3];

        await Assert.That(line.Split('\t').Length).IsEqualTo(4);
        await Assert.That(line).IsEqualTo("21.02.01\tЛестницы и пандусы\t3\t");
    }

    [Test]
    public async Task UniformatCode_UsesCatalogTitlesAndPrefixLevels()
    {
        var tree = CodeTreeBuilder.Build([new CodeEntry("B2010")], Catalog);

        var lines = RevitClassifierFile.BuildLines(tree);

        await Assert.That(lines.Count).IsEqualTo(4);
        await Assert.That(lines[1]).IsEqualTo("B\tShell\t1\t");
        await Assert.That(lines[2]).IsEqualTo("B20\tExterior Enclosure\t2\t");
        await Assert.That(lines[3]).IsEqualTo("B2010\tExterior Walls\t3\t");
    }

    [Test]
    public async Task StubCode_IsWrittenOnceWhenTheSetAlreadyContainsIt()
    {
        var tree = CodeTreeBuilder.Build([new CodeEntry("999", "Не рассчитывается")]);

        var lines = RevitClassifierFile.BuildLines(tree);

        await Assert.That(lines.Count).IsEqualTo(1);
        await Assert.That(lines[0]).IsEqualTo("999\tНе рассчитывается\t1\t");
    }

    [Test]
    public async Task EmptyTree_WritesOnlyTheStubCode()
    {
        var tree = CodeTreeBuilder.Build([]);

        var lines = RevitClassifierFile.BuildLines(tree);

        await Assert.That(lines.Count).IsEqualTo(1);
        await Assert.That(lines[0]).IsEqualTo("999\tНе рассчитывается\t1\t");
    }

    [Test]
    public async Task BuildText_EndsEveryLineWithACarriageReturnAndNewLine()
    {
        var tree = CodeTreeBuilder.Build([new CodeEntry("21.02.01")]);

        var text = RevitClassifierFile.BuildText(tree);

        await Assert.That(text.EndsWith("\r\n", StringComparison.Ordinal)).IsTrue();
        await Assert.That(text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(4);
    }
}
