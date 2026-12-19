using System.Text;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Core.Library;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the encoding of shared parameter files (ФОП): Revit reads ANSI, while
///     legacy files are UTF-8 without a BOM.
/// </summary>
public sealed class SharedParameterFileEncodingTests
{
    private readonly SharedParameterFileReader _reader = new SharedParameterFileReader();
    private readonly SharedParameterFileWriter _writer = new SharedParameterFileWriter();
    private string _root = null!;

    [Before(Test)]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "ModelInitializator.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [After(Test)]
    public void DeleteRoot()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task Ansi_RoundTripsCyrillicNames()
    {
        var path = Path.Combine(_root, "ФОП.txt");
        var definitions = CyrillicDefinitions();

        File.WriteAllText(path, _writer.Write(definitions), SharedParameterFileEncoding.Ansi);

        var parsed = _reader.Read(path);

        await Assert.That(parsed.Count).IsEqualTo(1);
        await Assert.That(parsed[0].Name).IsEqualTo("Код по классификатору");
        await Assert.That(parsed[0].Group).IsEqualTo("Прочее");
        await Assert.That(parsed[0].Description).IsEqualTo("Описание параметра");
    }

    [Test]
    public async Task LegacyUtf8WithoutBom_IsRead()
    {
        var path = Path.Combine(_root, "legacy.txt");
        File.WriteAllText(path, _writer.Write(CyrillicDefinitions()), new UTF8Encoding(false));

        var parsed = _reader.Read(path);

        await Assert.That(parsed.Count).IsEqualTo(1);
        await Assert.That(parsed[0].Name).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Utf8WithBom_IsRead()
    {
        var path = Path.Combine(_root, "bom.txt");
        File.WriteAllText(path, _writer.Write(CyrillicDefinitions()), new UTF8Encoding(true));

        var parsed = _reader.Read(path);

        await Assert.That(parsed.Count).IsEqualTo(1);
        await Assert.That(parsed[0].Name).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Utf16WithBom_IsRead()
    {
        var path = Path.Combine(_root, "utf16.txt");
        File.WriteAllText(path, _writer.Write(CyrillicDefinitions()), Encoding.Unicode);

        var parsed = _reader.Read(path);

        await Assert.That(parsed.Count).IsEqualTo(1);
        await Assert.That(parsed[0].Name).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Ascii_IsRead()
    {
        var path = Path.Combine(_root, "ascii.txt");
        var definitions = new List<SharedParameterDefinition>
        {
            new(Guid.NewGuid(), "Mark", "TEXT", string.Empty, "Identity Data", "Mark value")
        };

        File.WriteAllText(path, _writer.Write(definitions), Encoding.ASCII);

        var parsed = _reader.Read(path);

        await Assert.That(parsed.Count).IsEqualTo(1);
        await Assert.That(parsed[0].Name).IsEqualTo("Mark");
        await Assert.That(parsed[0].Description).IsEqualTo("Mark value");
    }

    [Test]
    public async Task Utf8WithBom_ReportsEncodingIssue()
    {
        var path = Path.Combine(_root, "bom.txt");
        File.WriteAllText(path, _writer.Write(CyrillicDefinitions()), new UTF8Encoding(true));

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.EncodingIssue).IsNotNull();
        await Assert.That(result.EncodingIssue!).Contains("UTF-8 с BOM");
        await Assert.That(result.Definitions[0].Name).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Utf8WithoutBom_ReportsEncodingIssue()
    {
        var path = Path.Combine(_root, "utf8.txt");
        File.WriteAllText(path, _writer.Write(CyrillicDefinitions()), new UTF8Encoding(false));

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.EncodingIssue).IsNotNull();
        await Assert.That(result.EncodingIssue!).Contains("UTF-8 без BOM");
        await Assert.That(result.Definitions[0].Name).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Utf16WithBom_ReportsEncodingIssue()
    {
        var path = Path.Combine(_root, "utf16.txt");
        File.WriteAllText(path, _writer.Write(CyrillicDefinitions()), Encoding.Unicode);

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.EncodingIssue).IsNotNull();
        await Assert.That(result.EncodingIssue!).Contains("UTF-16 (LE) с BOM");
        await Assert.That(result.Definitions[0].Name).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Utf16BigEndianWithBom_ReportsEncodingIssue()
    {
        var path = Path.Combine(_root, "utf16be.txt");
        var encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: true);
        File.WriteAllText(path, _writer.Write(CyrillicDefinitions()), encoding);

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.EncodingIssue).IsNotNull();
        await Assert.That(result.EncodingIssue!).Contains("UTF-16 (BE) с BOM");
        await Assert.That(result.Definitions[0].Name).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Utf16WithoutBom_ReportsEncodingIssue()
    {
        var path = Path.Combine(_root, "utf16-nobom.txt");
        File.WriteAllBytes(path, Encoding.Unicode.GetBytes(_writer.Write(CyrillicDefinitions())));

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.EncodingIssue).IsNotNull();
        await Assert.That(result.EncodingIssue!).Contains("UTF-16 (LE) без BOM");
        await Assert.That(result.Definitions[0].Name).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Ansi_HasNoEncodingIssue()
    {
        var path = Path.Combine(_root, "ansi.txt");
        File.WriteAllText(path, _writer.Write(CyrillicDefinitions()), SharedParameterFileEncoding.Ansi);

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.EncodingIssue).IsNull();
        await Assert.That(result.Definitions[0].Name).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Ascii_HasNoEncodingIssue()
    {
        var path = Path.Combine(_root, "ascii.txt");
        var definitions = new List<SharedParameterDefinition>
        {
            new(Guid.NewGuid(), "Mark", "TEXT", string.Empty, "Identity Data", "Mark value")
        };
        File.WriteAllText(path, _writer.Write(definitions), Encoding.ASCII);

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.EncodingIssue).IsNull();
        await Assert.That(result.Definitions[0].Name).IsEqualTo("Mark");
    }

    [Test]
    public async Task AnsiBytesValidAsUtf8_ReportsEncodingIssue()
    {
        var path = Path.Combine(_root, "ansi-as-utf8.txt");
        var definitions = new List<SharedParameterDefinition>
        {
            new(Guid.NewGuid(), "ВЁ", "TEXT", string.Empty, "Group", string.Empty)
        };
        File.WriteAllText(path, _writer.Write(definitions), SharedParameterFileEncoding.Ansi);

        var result = _reader.ReadWithDiagnostics(path);

        // The bytes are valid UTF-8, so the file is indistinguishable from a real UTF-8 file and
        // gets the issue. The load is blocked; the file itself stays intact.
        await Assert.That(result.EncodingIssue).IsNotNull();
        await Assert.That(result.EncodingIssue!).Contains("UTF-8 без BOM");
    }

    [Test]
    public async Task Utf8WithoutBomLatinAccent_DecodesNameAndReportsIssue()
    {
        var path = Path.Combine(_root, "utf8-cafe.txt");
        var definitions = new List<SharedParameterDefinition>
        {
            new(Guid.NewGuid(), "Café", "TEXT", string.Empty, "Group", string.Empty)
        };
        File.WriteAllText(path, _writer.Write(definitions), new UTF8Encoding(false));

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.EncodingIssue).IsNotNull();
        await Assert.That(result.EncodingIssue!).Contains("UTF-8 без BOM");
        await Assert.That(result.Definitions[0].Name).IsEqualTo("Café");
    }

    [Test]
    public async Task AnsiWithStrayNulBytes_HasNoEncodingIssue()
    {
        var path = Path.Combine(_root, "ansi-nul.txt");
        var content = SharedParameterFileEncoding.Ansi.GetBytes(_writer.Write(CyrillicDefinitions()));
        var padded = content.Length % 2 == 0 ? content : content.Concat(new byte[] { 0x20 }).ToArray();
        File.WriteAllBytes(path, padded.Concat(new byte[] { 0, 0 }).ToArray());

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.EncodingIssue).IsNull();
    }

    [Test]
    public async Task EmptyFile_HasNoEncodingIssue()
    {
        var path = Path.Combine(_root, "empty.txt");
        File.WriteAllBytes(path, Array.Empty<byte>());

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.Definitions.Count).IsEqualTo(0);
        await Assert.That(result.EncodingIssue).IsNull();
    }

    [Test]
    public async Task BomOnlyFile_HasNoEncodingIssue()
    {
        var path = Path.Combine(_root, "bom-only.txt");
        File.WriteAllBytes(path, new UTF8Encoding(true).GetPreamble());

        var result = _reader.ReadWithDiagnostics(path);

        await Assert.That(result.Definitions.Count).IsEqualTo(0);
        await Assert.That(result.EncodingIssue).IsNull();
    }

    private static List<SharedParameterDefinition> CyrillicDefinitions()
    {
        return new List<SharedParameterDefinition>
        {
            new(
                new Guid("2f3a1c9e-0000-0000-0000-000000000001"),
                "Код по классификатору",
                "TEXT",
                string.Empty,
                "Прочее",
                "Описание параметра")
        };
    }
}
