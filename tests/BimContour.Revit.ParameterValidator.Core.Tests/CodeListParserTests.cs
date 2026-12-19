using BimContour.Revit.ParameterValidator.Core.Validation;

namespace BimContour.Revit.ParameterValidator.Core.Tests;

/// <summary>
///     Parsing the user-entered placeholder code list: separators, trimming, de-duplication and
///     order.
/// </summary>
public sealed class CodeListParserTests
{
    [Test]
    public async Task Parse_NullOrBlank_ReturnsEmpty()
    {
        await Assert.That(CodeListParser.Parse(null).Count).IsEqualTo(0);
        await Assert.That(CodeListParser.Parse(string.Empty).Count).IsEqualTo(0);
        await Assert.That(CodeListParser.Parse("   \t\r\n").Count).IsEqualTo(0);
    }

    [Test]
    public async Task Parse_SplitsOnCommaSemicolonPipeWhitespaceAndLineBreaks()
    {
        var codes = CodeListParser.Parse("999, 12.03; 05.01|нет\r\n777\t888");

        await Assert.That(codes.Count).IsEqualTo(6);
        await Assert.That(codes[0]).IsEqualTo("999");
        await Assert.That(codes[1]).IsEqualTo("12.03");
        await Assert.That(codes[2]).IsEqualTo("05.01");
        await Assert.That(codes[3]).IsEqualTo("нет");
        await Assert.That(codes[4]).IsEqualTo("777");
        await Assert.That(codes[5]).IsEqualTo("888");
    }

    [Test]
    public async Task Parse_TrimsCodes()
    {
        var codes = CodeListParser.Parse("  999  ,\t05.01.02 ");

        await Assert.That(codes.Count).IsEqualTo(2);
        await Assert.That(codes[0]).IsEqualTo("999");
        await Assert.That(codes[1]).IsEqualTo("05.01.02");
    }

    [Test]
    public async Task Parse_DeDuplicatesCaseInsensitively_FirstOccurrenceKeepsItsSpelling()
    {
        var codes = CodeListParser.Parse("999, 999, Нет, НЕТ, нет");

        await Assert.That(codes.Count).IsEqualTo(2);
        await Assert.That(codes[0]).IsEqualTo("999");
        await Assert.That(codes[1]).IsEqualTo("Нет");
    }
}
