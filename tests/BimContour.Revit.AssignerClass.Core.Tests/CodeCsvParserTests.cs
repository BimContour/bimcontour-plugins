using BimContour.Revit.AssignerClass.Core.Import;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class CodeCsvParserTests
{
    [Test]
    public async Task CodeAndTitle_AreParsed()
    {
        var entries = CodeCsvParser.Parse("21.02.01;Лестницы\n21.02.02;Пандусы");

        await Assert.That(entries.Count).IsEqualTo(2);
        await Assert.That(entries[0].Code).IsEqualTo("21.02.01");
        await Assert.That(entries[0].Title).IsEqualTo("Лестницы");
        await Assert.That(entries[1].Title).IsEqualTo("Пандусы");
    }

    [Test]
    public async Task HeaderCommentsAndBlankLines_AreSkipped()
    {
        var entries = CodeCsvParser.Parse("код;наименование\n\n# комментарий\n21.01;Стены");

        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Code).IsEqualTo("21.01");
    }

    [Test]
    public async Task EnglishHeader_IsSkipped()
    {
        var entries = CodeCsvParser.Parse("Code;Title\n21.01;Walls");

        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Code).IsEqualTo("21.01");
    }

    [Test]
    public async Task CodeWithoutTitle_HasNullTitle()
    {
        var entries = CodeCsvParser.Parse("21.01");

        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Title).IsNull();
    }

    [Test]
    public async Task EmptyCodeField_ThrowsWithLineNumber()
    {
        await Assert.That(() => CodeCsvParser.Parse("21.01;Стены\n;Плохая строка"))
            .Throws<FormatException>()
            .WithMessageContaining("Line 2");
    }

    [Test]
    public async Task NullCsv_ThrowsArgumentNullException()
    {
        await Assert.That(() => CodeCsvParser.Parse(null!)).Throws<ArgumentNullException>();
    }
}
