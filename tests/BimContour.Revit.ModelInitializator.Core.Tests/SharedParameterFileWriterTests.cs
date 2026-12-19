using System;
using System.Collections.Generic;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Core.Library;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the shared parameter file (ФОП) serializer.
/// </summary>
public sealed class SharedParameterFileWriterTests
{
    private readonly SharedParameterFileWriter _writer = new SharedParameterFileWriter();
    private readonly SharedParameterFileReader _reader = new SharedParameterFileReader();

    [Test]
    public async Task Write_RoundTripsThroughReader()
    {
        var definitions = new List<SharedParameterDefinition>
        {
            new(new Guid("2f3a1c9e-0000-0000-0000-000000000001"), "Mark", "TEXT", string.Empty, "Identity Data", "Марка элемента"),
            new(new Guid("2f3a1c9e-0000-0000-0000-000000000002"), "Length", "LENGTH", "2000011", "Dimensions", string.Empty)
        };

        var parsed = _reader.Parse(_writer.Write(definitions));

        await Assert.That(parsed.Count).IsEqualTo(2);

        await Assert.That(parsed[0].Name).IsEqualTo("Mark");
        await Assert.That(parsed[0].Guid).IsEqualTo(definitions[0].Guid);
        await Assert.That(parsed[0].DataType).IsEqualTo("TEXT");
        await Assert.That(parsed[0].Group).IsEqualTo("Identity Data");
        await Assert.That(parsed[0].Description).IsEqualTo("Марка элемента");

        await Assert.That(parsed[1].Name).IsEqualTo("Length");
        await Assert.That(parsed[1].DataType).IsEqualTo("LENGTH");
        await Assert.That(parsed[1].DataCategory).IsEqualTo("2000011");
        await Assert.That(parsed[1].Group).IsEqualTo("Dimensions");
    }

    [Test]
    public async Task Write_PlacesEmptyGroupIntoDefaultGroup()
    {
        var definitions = new List<SharedParameterDefinition>
        {
            new(new Guid("2f3a1c9e-0000-0000-0000-000000000003"), "Param", "TEXT", string.Empty, string.Empty, "desc")
        };

        var parsed = _reader.Parse(_writer.Write(definitions));

        await Assert.That(parsed.Count).IsEqualTo(1);
        await Assert.That(parsed[0].Group).IsEqualTo(SharedParameterFileWriter.DefaultGroup);
    }

    [Test]
    public async Task Write_EmptyListProducesParseableFile()
    {
        var parsed = _reader.Parse(_writer.Write(Array.Empty<SharedParameterDefinition>()));

        await Assert.That(parsed.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Write_RoundTripsVisibleAndUserModifiableFlags()
    {
        var definitions = new List<SharedParameterDefinition>
        {
            new(new Guid("2f3a1c9e-0000-0000-0000-000000000010"), "Hidden", "TEXT", string.Empty, "Group", "desc", visible: false, userModifiable: false),
            new(new Guid("2f3a1c9e-0000-0000-0000-000000000011"), "Shown", "TEXT", string.Empty, "Group", "desc", visible: true, userModifiable: true)
        };

        var parsed = _reader.Parse(_writer.Write(definitions));

        await Assert.That(parsed.Count).IsEqualTo(2);
        await Assert.That(parsed[0].Visible).IsFalse();
        await Assert.That(parsed[0].UserModifiable).IsFalse();
        await Assert.That(parsed[1].Visible).IsTrue();
        await Assert.That(parsed[1].UserModifiable).IsTrue();
    }
}
