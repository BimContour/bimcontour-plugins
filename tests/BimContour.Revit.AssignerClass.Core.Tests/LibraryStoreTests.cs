using System.Text.Json;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Library;
using BimContour.Revit.AssignerClass.Core.Tests.TestDoubles;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class LibraryStoreTests
{
    private string _root = null!;

    [Before(Test)]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "assigner-tests-" + Guid.NewGuid().ToString("N"));
    }

    [After(Test)]
    public void DeleteRoot()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task CodeStore_SaveReadReplaceDelete_RoundTrips()
    {
        var store = new CodeLibraryStore(_root);
        store.EnsureLayout();

        store.Save("Рабочий набор", [
            new CodeEntry("21.02.01", "Лестницы"),
            new CodeEntry("21.02.02")
        ]);

        await Assert.That(store.ListNames().Count).IsEqualTo(1);
        await Assert.That(store.ListNames()[0]).IsEqualTo("Рабочий набор");
        await Assert.That(File.Exists(Path.Combine(_root, "Коды", "Рабочий набор.json"))).IsTrue();

        var restored = store.Read("Рабочий набор");
        await Assert.That(restored.Count).IsEqualTo(2);
        await Assert.That(restored[0].Code).IsEqualTo("21.02.01");
        await Assert.That(restored[0].Title).IsEqualTo("Лестницы");
        await Assert.That(restored[1].Title).IsNull();

        store.Save("Рабочий набор", [new CodeEntry("21.03", "Новое")]);
        await Assert.That(store.ListNames().Count).IsEqualTo(1);
        await Assert.That(store.Read("Рабочий набор")[0].Code).IsEqualTo("21.03");

        store.Delete("Рабочий набор");
        await Assert.That(store.ListNames().Count).IsEqualTo(0);
    }

    [Test]
    public async Task CodeStore_LegacyCategories_AreIgnored()
    {
        var store = new CodeLibraryStore(_root);
        store.EnsureLayout();
        File.WriteAllText(
            Path.Combine(_root, "Коды", "Старая.json"),
            """{"version":1,"codes":[{"code":"05.01.02","title":"Форшахта","categories":["Стены"]}]}""");

        var restored = store.Read("Старая");

        await Assert.That(restored.Count).IsEqualTo(1);
        await Assert.That(restored[0].Code).IsEqualTo("05.01.02");
        await Assert.That(restored[0].Title).IsEqualTo("Форшахта");
    }

    [Test]
    public async Task CodeStore_EncodesInvalidCharactersInName()
    {
        var store = new CodeLibraryStore(_root);
        var invalid = Path.GetInvalidFileNameChars().First(character => character != '\0');
        var name = "a" + invalid + "b";

        store.Save(name, [new CodeEntry("21.01", "Стены")]);

        var expected = LibraryNameExpectations.EncodeInvalid(name);
        await Assert.That(File.Exists(Path.Combine(_root, "Коды", expected + ".json"))).IsTrue();
        await Assert.That(store.ListNames()[0]).IsEqualTo(expected);
        await Assert.That(store.Read(name)[0].Code).IsEqualTo("21.01");
    }

    [Test]
    public async Task CodeStore_EncodedSeparator_DoesNotCollideWithUnderscore()
    {
        var store = new CodeLibraryStore(_root);
        store.Save("a/b", [new CodeEntry("21.01")]);
        store.Save("a_b", [new CodeEntry("21.02")]);

        await Assert.That(store.ListNames().Count).IsEqualTo(2);
        await Assert.That(store.Read("a/b")[0].Code).IsEqualTo("21.01");
        await Assert.That(store.Read("a_b")[0].Code).IsEqualTo("21.02");
    }

    [Test]
    public async Task CodeStore_PercentInName_IsPercentEncoded()
    {
        var store = new CodeLibraryStore(_root);
        store.Save("100% готово", [new CodeEntry("21.01")]);

        var names = store.ListNames();

        await Assert.That(names.Count).IsEqualTo(1);
        await Assert.That(names[0]).IsEqualTo("100%25 готово");
        await Assert.That(File.Exists(Path.Combine(_root, "Коды", "100%25 готово.json"))).IsTrue();
        await Assert.That(store.Read("100% готово")[0].Code).IsEqualTo("21.01");
    }

    [Test]
    public async Task CodeStore_ReadAndDelete_AcceptTheListedName()
    {
        var store = new CodeLibraryStore(_root);
        var longName = new string('x', 120);
        var coded = new (string Name, string Code)[]
        {
            ("a/b", "21.01"),
            ("100% готово", "21.02"),
            (longName, "21.03")
        };

        foreach (var entry in coded) store.Save(entry.Name, [new CodeEntry(entry.Code)]);

        var listed = store.ListNames();
        await Assert.That(listed.Count).IsEqualTo(coded.Length);

        foreach (var entry in coded)
        {
            var fileName = LibraryFileNames.Sanitize(entry.Name);

            await Assert.That(listed.Any(name => name == fileName)).IsTrue();
            await Assert.That(store.Read(fileName)[0].Code).IsEqualTo(entry.Code);
        }

        foreach (var fileName in listed) store.Delete(fileName);
        await Assert.That(store.ListNames().Count).IsEqualTo(0);
    }

    [Test]
    public async Task CodeStore_ReservedName_AndUnderscoreSibling_AreDistinct()
    {
        var store = new CodeLibraryStore(_root);
        store.Save("CON", [new CodeEntry("21.01")]);
        store.Save("_CON", [new CodeEntry("21.02")]);

        var names = store.ListNames();

        await Assert.That(names.Count).IsEqualTo(2);
        await Assert.That(names.Any(name => name == "%5FCON")).IsTrue();
        await Assert.That(names.Any(name => name == "_CON")).IsTrue();
        await Assert.That(File.Exists(Path.Combine(_root, "Коды", "%5FCON.json"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(_root, "Коды", "_CON.json"))).IsTrue();
        await Assert.That(store.Read("CON")[0].Code).IsEqualTo("21.01");
        await Assert.That(store.Read("%5FCON")[0].Code).IsEqualTo("21.01");
        await Assert.That(store.Read("_CON")[0].Code).IsEqualTo("21.02");
    }

    [Test]
    public async Task CodeStore_LongName_IsTruncatedWithHashSuffix()
    {
        var store = new CodeLibraryStore(_root);
        var longName = new string('x', 120);
        var sibling = new string('x', 80) + new string('y', 40);

        store.Save(longName, [new CodeEntry("21.01")]);
        store.Save(sibling, [new CodeEntry("21.02")]);

        var expected = LibraryNameExpectations.LongName(longName);
        var names = store.ListNames();

        await Assert.That(expected.Length).IsEqualTo(LibraryFileNames.MaxComponentLength);
        await Assert.That(names.Count).IsEqualTo(2);
        await Assert.That(names.Any(name => name == expected)).IsTrue();
        await Assert.That(store.Read(longName)[0].Code).IsEqualTo("21.01");
        await Assert.That(store.Read(sibling)[0].Code).IsEqualTo("21.02");
        await Assert.That(store.Read(LibraryFileNames.Sanitize(longName))[0].Code).IsEqualTo("21.01");
    }

    [Test]
    public async Task Sanitize_IsIdempotent()
    {
        var names = new[]
        {
            "a/b",
            "100% готово",
            new string('x', 120),
            "CON",
            "_CON",
            "%2F",
            "  spaced  ",
            ".."
        };

        foreach (var name in names)
        {
            var once = LibraryFileNames.Sanitize(name);
            var twice = LibraryFileNames.Sanitize(once);

            await Assert.That(twice).IsEqualTo(once);
        }
    }

    [Test]
    public async Task CodeStore_LongNameWithSurrogateAtLimit_StaysAValidRoundTrip()
    {
        var store = new CodeLibraryStore(_root);
        var longName = new string('x', 70) + "😀" + new string('y', 40);

        store.Save(longName, [new CodeEntry("21.01")]);

        var names = store.ListNames();

        await Assert.That(names.Count).IsEqualTo(1);
        await Assert.That(names[0].Contains("\uD83D")).IsFalse();
        await Assert.That(names[0].Contains("\uDE00")).IsFalse();
        await Assert.That(store.Read(names[0])[0].Code).IsEqualTo("21.01");
    }

    [Test]
    public async Task Sanitize_TruncatesToExactlyTheLimit()
    {
        var longName = new string('x', 120);
        var sanitized = LibraryFileNames.Sanitize(longName);

        await Assert.That(sanitized.Length).IsEqualTo(LibraryFileNames.MaxComponentLength);
        await Assert.That(sanitized).IsEqualTo(LibraryNameExpectations.LongName(longName));
        await Assert.That(sanitized.StartsWith(new string('x', LibraryFileNames.MaxComponentLength - 9), StringComparison.Ordinal))
            .IsTrue();
        await Assert.That(sanitized[LibraryFileNames.MaxComponentLength - 9]).IsEqualTo('~');
    }

    [Test]
    public async Task CodeStore_TraversalNames_StayInsideLibrary()
    {
        var store = new CodeLibraryStore(_root);
        store.Save(Path.Combine("..", "..", "escape"), [new CodeEntry("21.01")]);
        store.Save("..", [new CodeEntry("21.02")]);
        store.Save(".", [new CodeEntry("21.03")]);
        store.Save(Path.GetFullPath(Path.Combine(_root, "..", "absolute-escape")), [new CodeEntry("21.04")]);

        var codesDirectory = Path.GetFullPath(Path.Combine(_root, "Коды"));
        var files = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);

        await Assert.That(files.Length).IsEqualTo(3);

        foreach (var file in files)
            await Assert.That(Path.GetFullPath(file).StartsWith(codesDirectory, StringComparison.OrdinalIgnoreCase))
                .IsTrue();

        await Assert.That(store.ListNames().Any(name => name == "untitled")).IsTrue();
    }

    [Test]
    public async Task CodeStore_Save_LeavesNoTemporaryFiles()
    {
        var store = new CodeLibraryStore(_root);
        store.Save("Набор", [new CodeEntry("21.01")]);
        store.Save("Набор", [new CodeEntry("21.02")]);

        var temporary = Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories);

        await Assert.That(temporary.Length).IsEqualTo(0);
        await Assert.That(store.Read("Набор")[0].Code).IsEqualTo("21.02");
    }

    [Test]
    public async Task CodeStore_MissingFile_ThrowsFileNotFoundException()
    {
        var store = new CodeLibraryStore(_root);

        await Assert.That(() => store.Read("missing")).Throws<FileNotFoundException>();
        await Assert.That(() => store.Delete("missing")).Throws<FileNotFoundException>();
    }

    [Test]
    public async Task CodeStore_Rename_MovesTheSetWithoutRewriting()
    {
        var store = new CodeLibraryStore(_root);
        store.Save("Старое имя", [new CodeEntry("21.01", "Стены")]);

        store.Rename("Старое имя", "Новое имя");

        var names = store.ListNames();
        await Assert.That(names.Count).IsEqualTo(1);
        await Assert.That(names[0]).IsEqualTo("Новое имя");
        await Assert.That(store.Exists("Старое имя")).IsFalse();
        await Assert.That(store.Read("Новое имя")[0].Code).IsEqualTo("21.01");
        await Assert.That(store.Read("Новое имя")[0].Title).IsEqualTo("Стены");
        await Assert.That(() => store.Delete("Старое имя")).Throws<FileNotFoundException>();
    }

    [Test]
    public async Task CodeStore_Rename_ToExistingName_ThrowsAndKeepsBothSets()
    {
        var store = new CodeLibraryStore(_root);
        store.Save("А", [new CodeEntry("21.01")]);
        store.Save("Б", [new CodeEntry("21.02")]);

        await Assert.That(() => store.Rename("А", "Б")).Throws<IOException>();

        await Assert.That(store.ListNames().Count).IsEqualTo(2);
        await Assert.That(store.Read("А")[0].Code).IsEqualTo("21.01");
        await Assert.That(store.Read("Б")[0].Code).IsEqualTo("21.02");
    }

    [Test]
    public async Task CodeStore_Rename_Missing_ThrowsFileNotFoundException()
    {
        var store = new CodeLibraryStore(_root);

        await Assert.That(() => store.Rename("нет", "новое")).Throws<FileNotFoundException>();
    }

    [Test]
    public async Task CodeStore_Rename_ToEncodedEquivalent_IsANoOp()
    {
        var store = new CodeLibraryStore(_root);
        store.Save("a/b", [new CodeEntry("21.01")]);

        // The store resolves both spellings to the same file: moving it onto itself must not
        // delete the set.
        store.Rename("a/b", "a%2Fb");

        await Assert.That(store.ListNames().Count).IsEqualTo(1);
        await Assert.That(store.Read("a/b")[0].Code).IsEqualTo("21.01");
    }

    [Test]
    public async Task PositionsStore_SaveReadDelete_RoundTrips()
    {
        var store = new PositionsLibraryStore(_root);
        store.EnsureLayout();

        store.Save("Набор", [
            new ClassifierPosition("21.02.01", "Лестницы"),
            new ClassifierPosition("21.02.02", null)
        ]);

        await Assert.That(store.ListNames()[0]).IsEqualTo("Набор");

        var restored = store.Read("Набор");
        await Assert.That(restored.Count).IsEqualTo(2);
        await Assert.That(restored[0].Description).IsEqualTo("Лестницы");
        await Assert.That(restored[1].Description).IsNull();

        var json = File.ReadAllText(Path.Combine(_root, "Контексты позиций", "Набор.json"));
        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("name").GetString()).IsEqualTo("Набор");

        store.Delete("Набор");
        await Assert.That(store.ListNames().Count).IsEqualTo(0);
    }

    [Test]
    public async Task PositionsStore_LegacyCategories_AreIgnored()
    {
        var store = new PositionsLibraryStore(_root);
        store.EnsureLayout();
        File.WriteAllText(
            Path.Combine(_root, "Контексты позиций", "Старый.json"),
            """{"version":1,"name":"Старый","positions":[{"code":"05.01.02","description":"Форшахта","allowedCategoryNames":["OST_Walls"]}]}""");

        var restored = store.Read("Старый");

        await Assert.That(restored.Count).IsEqualTo(1);
        await Assert.That(restored[0].Code).IsEqualTo("05.01.02");
        await Assert.That(restored[0].Description).IsEqualTo("Форшахта");
    }
}
