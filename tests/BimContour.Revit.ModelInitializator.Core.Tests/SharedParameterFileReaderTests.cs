using System;
using BimContour.Revit.ModelInitializator.Core.Library;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the shared parameter file (ФОП) parser.
/// </summary>
public sealed class SharedParameterFileReaderTests
{
    private readonly SharedParameterFileReader _reader = new SharedParameterFileReader();

    [Test]
    public async Task Parse_ReadsGroupsAndParameters()
    {
        var content =
            "# This is a Revit shared parameter file.\r\n" +
            "*META\tVERSION\tMINVERSION\r\n" +
            "META\t2\t1\r\n" +
            "*GROUP\tID\tNAME\r\n" +
            "GROUP\t1\tIdentity Data\r\n" +
            "GROUP\t2\tDimensions\r\n" +
            "*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\r\n" +
            "PARAM\t2f3a1c9e-0000-0000-0000-000000000001\tMark\tTEXT\t\t1\t1\tМарка элемента\t1\r\n" +
            "PARAM\t2f3a1c9e-0000-0000-0000-000000000002\tLength\tLENGTH\t2000011\t2\t1\t\t1\r\n";

        var parameters = _reader.Parse(content);

        await Assert.That(parameters.Count).IsEqualTo(2);

        await Assert.That(parameters[0].Name).IsEqualTo("Mark");
        await Assert.That(parameters[0].Guid).IsEqualTo(new Guid("2f3a1c9e-0000-0000-0000-000000000001"));
        await Assert.That(parameters[0].DataType).IsEqualTo("TEXT");
        await Assert.That(parameters[0].DataCategory).IsEqualTo(string.Empty);
        await Assert.That(parameters[0].Group).IsEqualTo("Identity Data");
        await Assert.That(parameters[0].Description).IsEqualTo("Марка элемента");

        await Assert.That(parameters[1].Name).IsEqualTo("Length");
        await Assert.That(parameters[1].DataType).IsEqualTo("LENGTH");
        await Assert.That(parameters[1].DataCategory).IsEqualTo("2000011");
        await Assert.That(parameters[1].Group).IsEqualTo("Dimensions");
        await Assert.That(parameters[1].Description).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Parse_SkipsMalformedParameterLines()
    {
        var content =
            "*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\n" +
            "PARAM\tnot-a-guid\tBroken\tTEXT\t\t1\t1\tdesc\t1\n" +
            "PARAM\t2f3a1c9e-0000-0000-0000-000000000003\t\tTEXT\t\t1\t1\tdesc\t1\n" +
            "PARAM\t2f3a1c9e-0000-0000-0000-000000000004\tValid\tLENGTH\t\t1\t1\tdesc\t1\n";

        var parameters = _reader.Parse(content);

        await Assert.That(parameters.Count).IsEqualTo(1);
        await Assert.That(parameters[0].Name).IsEqualTo("Valid");
    }

    [Test]
    public async Task Parse_UnknownGroupFallsBackToEmpty()
    {
        var content =
            "*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\n" +
            "PARAM\t2f3a1c9e-0000-0000-0000-000000000005\tOrphan\tTEXT\t\t99\t1\tdesc\t1\n";

        var parameters = _reader.Parse(content);

        await Assert.That(parameters.Count).IsEqualTo(1);
        await Assert.That(parameters[0].Group).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Parse_ReadsVisibleAndUserModifiableFlags()
    {
        var content =
            "*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\n" +
            "PARAM\t2f3a1c9e-0000-0000-0000-000000000006\tHidden\tTEXT\t\t1\t0\tdesc\t0\n" +
            "PARAM\t2f3a1c9e-0000-0000-0000-000000000007\tShown\tTEXT\t\t1\t1\tdesc\t1\n";

        var parameters = _reader.Parse(content);

        await Assert.That(parameters.Count).IsEqualTo(2);
        await Assert.That(parameters[0].Visible).IsFalse();
        await Assert.That(parameters[0].UserModifiable).IsFalse();
        await Assert.That(parameters[1].Visible).IsTrue();
        await Assert.That(parameters[1].UserModifiable).IsTrue();
    }
}
