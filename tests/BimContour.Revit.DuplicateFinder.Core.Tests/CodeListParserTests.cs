using BimContour.Revit.DuplicateFinder.Core.Detection;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

/// <summary>
///     The parser of the user-entered exclusion list: placeholder codes such as «999» must be usable
///     as a comma-separated text field and compared case-insensitively.
/// </summary>
public sealed class CodeListParserTests
{
    [Test]
    public async Task Parse_SingleCode_ReturnsIt()
    {
        var codes = CodeListParser.Parse("999");

        await Assert.That(codes.Count).IsEqualTo(1);
        await Assert.That(codes[0]).IsEqualTo("999");
    }

    [Test]
    public async Task Parse_AllSupportedSeparators_SplitTheCodes()
    {
        var codes = CodeListParser.Parse("999, 888;777|666 555\r\n444");

        await Assert.That(string.Join(",", codes)).IsEqualTo("999,888,777,666,555,444");
    }

    [Test]
    public async Task Parse_Duplicates_AreRemovedCaseInsensitivelyKeepingTheFirst()
    {
        var codes = CodeListParser.Parse("999, 999, 999 ; 12.03, 12.03");

        await Assert.That(string.Join(",", codes)).IsEqualTo("999,12.03");
    }

    [Test]
    public async Task Parse_TrimsTokens()
    {
        var codes = CodeListParser.Parse(" 999 ,  12.03  ");

        await Assert.That(string.Join(",", codes)).IsEqualTo("999,12.03");
    }

    [Test]
    public async Task Parse_NullOrBlank_ReturnsEmptyList()
    {
        await Assert.That(CodeListParser.Parse(null).Count).IsEqualTo(0);
        await Assert.That(CodeListParser.Parse("").Count).IsEqualTo(0);
        await Assert.That(CodeListParser.Parse("   ,;  ").Count).IsEqualTo(0);
    }

    [Test]
    public async Task Parse_KeepsTheUserOrder()
    {
        var codes = CodeListParser.Parse("777, 999, 12.03");

        await Assert.That(string.Join(",", codes)).IsEqualTo("777,999,12.03");
    }
}
