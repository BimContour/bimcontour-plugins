using BimContour.Revit.AssignerClass.Core.Import;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class CodeJsonParserTests
{
    [Test]
    public async Task LibraryFilePayload_IsParsed()
    {
        var entries = CodeJsonParser.Parse(
            """{"version":1,"codes":[{"code":"21.01","title":"Стены"},{"code":"21.02"}]}""");

        await Assert.That(entries.Count).IsEqualTo(2);
        await Assert.That(entries[0].Code).IsEqualTo("21.01");
        await Assert.That(entries[0].Title).IsEqualTo("Стены");
        await Assert.That(entries[1].Code).IsEqualTo("21.02");
        await Assert.That(entries[1].Title).IsNull();
    }

    [Test]
    public async Task BareArray_IsParsed()
    {
        var entries = CodeJsonParser.Parse(
            """[{"code":"21.01"},{"code":"21.02","title":"Лестницы"}]""");

        await Assert.That(entries.Count).IsEqualTo(2);
        await Assert.That(entries[0].Title).IsNull();
        await Assert.That(entries[1].Title).IsEqualTo("Лестницы");
    }

    [Test]
    public async Task LegacyCategoriesField_IsIgnored()
    {
        var entries = CodeJsonParser.Parse(
            """{"version":1,"codes":[{"code":"21.01","title":"Стены","categories":["Стены","Каркас несущий"]}]}""");

        // Files saved before the categories were dropped must keep working.
        await Assert.That(entries[0].Code).IsEqualTo("21.01");
        await Assert.That(entries[0].Title).IsEqualTo("Стены");
    }

    [Test]
    public async Task MalformedJson_ThrowsFormatException()
    {
        await Assert.That(() => CodeJsonParser.Parse("{not json")).Throws<FormatException>();
    }

    [Test]
    public async Task ObjectWithoutCodes_ThrowsFormatException()
    {
        await Assert.That(() => CodeJsonParser.Parse("""{"version":1}""")).Throws<FormatException>();
    }

    [Test]
    public async Task NullJson_ThrowsArgumentNullException()
    {
        await Assert.That(() => CodeJsonParser.Parse(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task EmptyJson_ThrowsFormatException()
    {
        await Assert.That(() => CodeJsonParser.Parse("   ")).Throws<FormatException>();
    }

    [Test]
    public async Task NullElementInCodes_ThrowsFormatExceptionWithPosition()
    {
        await Assert.That(() => CodeJsonParser.Parse("""{"codes":[{"code":"21.01"},null]}"""))
            .Throws<FormatException>()
            .WithMessageContaining("entry 2");
    }

    [Test]
    public async Task NullElementInBareArray_ThrowsFormatException()
    {
        await Assert.That(() => CodeJsonParser.Parse("[null]"))
            .Throws<FormatException>()
            .WithMessageContaining("entry 1");
    }

    [Test]
    public async Task ElementWithoutCode_ThrowsFormatExceptionWithPosition()
    {
        await Assert.That(() => CodeJsonParser.Parse("""{"codes":[{"title":"Без кода"},{"code":"21.01"}]}"""))
            .Throws<FormatException>()
            .WithMessageContaining("entry 1");
    }

    [Test]
    public async Task WhitespaceCode_ThrowsFormatException()
    {
        await Assert.That(() => CodeJsonParser.Parse("""[{"code":"   "}]"""))
            .Throws<FormatException>()
            .WithMessageContaining("entry 1");
    }

    [Test]
    public async Task CodeAndTitle_AreTrimmed()
    {
        var entries = CodeJsonParser.Parse("""{"codes":[{"code":" 21.01 ","title":" Стены "}]}""");

        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Code).IsEqualTo("21.01");
        await Assert.That(entries[0].Title).IsEqualTo("Стены");
    }

    [Test]
    public async Task NullTitle_StaysNull()
    {
        var entries = CodeJsonParser.Parse("""{"codes":[{"code":"21.01","title":null}]}""");

        await Assert.That(entries[0].Title).IsNull();
    }
}
