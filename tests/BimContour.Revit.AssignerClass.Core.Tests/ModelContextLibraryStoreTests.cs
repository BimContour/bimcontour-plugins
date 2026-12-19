using BimContour.Revit.AssignerClass.Core.Library;

namespace BimContour.Revit.AssignerClass.Core.Tests;

/// <summary>
///     The shared «Контексты моделей» folder keeps the rules generated in one model so the other
///     documents of the object can attach them: the store lists what is there (newest first), lets the
///     panel compare a generated name with the folder and saves the generated file. A name that is not
///     a plain file component must not escape the folder.
/// </summary>
public sealed class ModelContextLibraryStoreTests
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
    public async Task ListFiles_MissingFolder_ReturnsEmptyList()
    {
        var store = new ModelContextLibraryStore(_root);

        await Assert.That(store.ListFiles().Count).IsEqualTo(0);
    }

    [Test]
    public async Task SaveFile_WritesIntoTheSharedFolder()
    {
        var store = new ModelContextLibraryStore(_root);

        store.SaveFile("Корпус 1.md", "# Правила");

        var path = Path.Combine(_root, "Контексты моделей", "Корпус 1.md");
        await Assert.That(File.Exists(path)).IsTrue();
        await Assert.That(File.ReadAllText(path)).IsEqualTo("# Правила");
        await Assert.That(store.Exists("Корпус 1.md")).IsTrue();
    }

    [Test]
    public async Task ListFiles_ReturnsNewestFirst()
    {
        var store = new ModelContextLibraryStore(_root);
        store.SaveFile("старый.md", "old");
        store.SaveFile("новый.md", "new");

        var oldTime = new DateTime(2026, 11, 17, 9, 0, 0, DateTimeKind.Utc);
        var newTime = new DateTime(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(store.FilePath("старый.md"), oldTime);
        File.SetLastWriteTimeUtc(store.FilePath("новый.md"), newTime);

        var files = store.ListFiles();

        await Assert.That(files.Count).IsEqualTo(2);
        await Assert.That(files[0].FileName).IsEqualTo("новый.md");
        await Assert.That(files[1].FileName).IsEqualTo("старый.md");
        await Assert.That(files[0].ModifiedUtc).IsEqualTo(newTime);
        await Assert.That(files[0].SizeBytes).IsEqualTo(3);
    }

    [Test]
    public async Task SaveFile_OverwritesContentAndKeepsOneFile()
    {
        var store = new ModelContextLibraryStore(_root);

        store.SaveFile("Корпус 1.md", "first");
        store.SaveFile("Корпус 1.md", "second");

        await Assert.That(store.ListFiles().Count).IsEqualTo(1);
        await Assert.That(File.ReadAllText(store.FilePath("Корпус 1.md"))).IsEqualTo("second");
    }

    [Test]
    public async Task Exists_UnknownName_IsFalse()
    {
        var store = new ModelContextLibraryStore(_root);

        await Assert.That(store.Exists("нет такого.md")).IsFalse();
    }

    [Test]
    public async Task FilePath_CombinesTheRootWithTheSharedFolder()
    {
        var store = new ModelContextLibraryStore(_root);

        await Assert.That(store.FilePath("Корпус 1.md"))
            .IsEqualTo(Path.Combine(_root, "Контексты моделей", "Корпус 1.md"));
        await Assert.That(store.DirectoryPath).IsEqualTo(Path.Combine(_root, "Контексты моделей"));
    }

    [Test]
    public async Task ListFiles_IncludesAFileDroppedIntoTheFolder()
    {
        var store = new ModelContextLibraryStore(_root);
        Directory.CreateDirectory(store.DirectoryPath);
        File.WriteAllText(Path.Combine(store.DirectoryPath, "заметки.md"), "ручные заметки");

        var files = store.ListFiles();

        await Assert.That(files.Count).IsEqualTo(1);
        await Assert.That(files[0].FileName).IsEqualTo("заметки.md");
    }

    [Test]
    public async Task ListFiles_IgnoresSubdirectories()
    {
        var store = new ModelContextLibraryStore(_root);
        store.SaveFile("Корпус 1.md", "text");
        Directory.CreateDirectory(Path.Combine(store.DirectoryPath, "архив"));

        await Assert.That(store.ListFiles().Count).IsEqualTo(1);
    }

    [Test]
    public async Task SaveFile_NameWithSeparator_IsRejectedAndWritesNothing()
    {
        var store = new ModelContextLibraryStore(_root);
        var escapeName = "escape-" + Guid.NewGuid().ToString("N") + ".md";

        await Assert.That(() => store.SaveFile(Path.Combine("..", escapeName), "content"))
            .Throws<ArgumentException>();

        await Assert.That(File.Exists(Path.Combine(_root, "..", escapeName))).IsFalse();
        await Assert.That(Directory.Exists(_root)).IsFalse();
    }

    [Test]
    public async Task SaveFile_RootedPath_IsRejected()
    {
        var store = new ModelContextLibraryStore(_root);

        await Assert.That(() => store.SaveFile(Path.Combine(_root, "abs.md"), "content"))
            .Throws<ArgumentException>();
        await Assert.That(() => store.FilePath(string.Empty)).Throws<ArgumentException>();
    }

    [Test]
    public async Task SaveFile_NullContent_Throws()
    {
        var store = new ModelContextLibraryStore(_root);

        await Assert.That(() => store.SaveFile("Корпус 1.md", null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Root_IsReadOnEveryAccess()
    {
        var otherRoot = Path.Combine(Path.GetTempPath(), "assigner-tests-" + Guid.NewGuid().ToString("N"));
        var current = _root;

        try
        {
            var store = new ModelContextLibraryStore(() => current);
            store.SaveFile("Корпус 1.md", "text");

            current = otherRoot;

            await Assert.That(store.Root).IsEqualTo(otherRoot);
            await Assert.That(store.Exists("Корпус 1.md")).IsFalse();

            store.SaveFile("Корпус 2.md", "text");

            await Assert.That(File.Exists(Path.Combine(otherRoot, "Контексты моделей", "Корпус 2.md"))).IsTrue();
        }
        finally
        {
            if (Directory.Exists(otherRoot)) Directory.Delete(otherRoot, true);
        }
    }
}
