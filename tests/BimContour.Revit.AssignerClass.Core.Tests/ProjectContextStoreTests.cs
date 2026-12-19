using BimContour.Revit.AssignerClass.Core.Library;
using BimContour.Revit.AssignerClass.Core.Tests.TestDoubles;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class ProjectContextStoreTests
{
    private const string DocumentKey = "house.rvt:Дом";

    private string _root = null!;
    private string _sources = null!;

    [Before(Test)]
    public void CreateRoots()
    {
        _root = Path.Combine(Path.GetTempPath(), "assigner-tests-" + Guid.NewGuid().ToString("N"));
        _sources = Path.Combine(Path.GetTempPath(), "assigner-sources-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_sources);
    }

    [After(Test)]
    public void DeleteRoots()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        if (Directory.Exists(_sources)) Directory.Delete(_sources, true);
    }

    [Test]
    public async Task AddFiles_CopiesAndIndexesContextFiles()
    {
        var source = Path.Combine(_sources, "project.md");
        File.WriteAllText(source, "Проектная документация");

        var store = new ProjectContextStore(_root);
        store.AddFiles(DocumentKey, [source]);

        var folder = Path.Combine(_root, "Проекты", LibraryNameExpectations.EncodeInvalid(DocumentKey));
        await Assert.That(File.Exists(Path.Combine(folder, "project.md"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(folder, "context.json"))).IsTrue();

        var files = store.ListFiles(DocumentKey);
        await Assert.That(files.Count).IsEqualTo(1);
        await Assert.That(files[0].FileName).IsEqualTo("project.md");
        await Assert.That(store.ReadFile(DocumentKey, "project.md")).IsEqualTo("Проектная документация");
    }

    [Test]
    public async Task ReadFileHead_LongFile_ReturnsOnlyThePrefix()
    {
        var store = new ProjectContextStore(_root);
        store.SaveFile(DocumentKey, "long.txt", new string('ж', 100));

        var head = store.ReadFileHead(DocumentKey, "long.txt", 10);

        await Assert.That(head).IsEqualTo(new string('ж', 10));
    }

    [Test]
    public async Task ReadFileHead_ShortFile_ReturnsWholeContent()
    {
        var store = new ProjectContextStore(_root);
        store.SaveFile(DocumentKey, "short.txt", "Проект");

        await Assert.That(store.ReadFileHead(DocumentKey, "short.txt", 100)).IsEqualTo("Проект");
    }

    [Test]
    public async Task Index_SurvivesStoreRecreation()
    {
        var source = Path.Combine(_sources, "context.txt");
        File.WriteAllText(source, "text");

        new ProjectContextStore(_root).AddFiles(DocumentKey, [source]);

        var reopened = new ProjectContextStore(_root);
        var files = reopened.ListFiles(DocumentKey);

        await Assert.That(files.Count).IsEqualTo(1);
        await Assert.That(files[0].FileName).IsEqualTo("context.txt");
        await Assert.That(reopened.ReadFile(DocumentKey, "context.txt")).IsEqualTo("text");
    }

    [Test]
    public async Task SaveFile_OverwritesContentAndKeepsOneIndexEntry()
    {
        var store = new ProjectContextStore(_root);

        store.SaveFile(DocumentKey, "notes.md", "first");
        store.SaveFile(DocumentKey, "notes.md", "second");

        await Assert.That(store.ListFiles(DocumentKey).Count).IsEqualTo(1);
        await Assert.That(store.ReadFile(DocumentKey, "notes.md")).IsEqualTo("second");
    }

    [Test]
    public async Task DeleteFile_RemovesFileAndIndexEntry()
    {
        var store = new ProjectContextStore(_root);
        store.SaveFile(DocumentKey, "notes.md", "text");

        store.DeleteFile(DocumentKey, "notes.md");

        await Assert.That(store.ListFiles(DocumentKey).Count).IsEqualTo(0);
        await Assert.That(() => store.ReadFile(DocumentKey, "notes.md")).Throws<FileNotFoundException>();
    }

    [Test]
    public async Task FileName_WithSeparator_IsEncoded()
    {
        var store = new ProjectContextStore(_root);
        store.SaveFile(DocumentKey, "a/b", "content");

        var expected = LibraryNameExpectations.EncodeInvalid("a/b");
        var folder = Path.Combine(_root, "Проекты", LibraryNameExpectations.EncodeInvalid(DocumentKey));

        await Assert.That(File.Exists(Path.Combine(folder, expected))).IsTrue();
        await Assert.That(store.ReadFile(DocumentKey, "a/b")).IsEqualTo("content");
        await Assert.That(store.ListFiles(DocumentKey)[0].FileName).IsEqualTo(expected);
    }

    [Test]
    public async Task FileName_ReservedWindowsName_GetsEncodedPrefix()
    {
        var store = new ProjectContextStore(_root);
        store.SaveFile(DocumentKey, "NUL.txt", "text");

        await Assert.That(store.ListFiles(DocumentKey)[0].FileName).IsEqualTo("%5FNUL.txt");
        await Assert.That(store.ReadFile(DocumentKey, "NUL.txt")).IsEqualTo("text");
        await Assert.That(store.ReadFile(DocumentKey, "%5FNUL.txt")).IsEqualTo("text");
        await Assert.That(() => store.ReadFile(DocumentKey, "_NUL.txt")).Throws<FileNotFoundException>();
    }

    [Test]
    public async Task ListedFileNames_RoundTrip_ForEncodedAndLongNames()
    {
        var store = new ProjectContextStore(_root);
        var names = new[] { "a/b", "100% готово.md", new string('x', 120) + ".md" };

        foreach (var name in names) store.SaveFile(DocumentKey, name, "content:" + name);

        var listed = store.ListFiles(DocumentKey).Select(file => file.FileName).ToArray();
        await Assert.That(listed.Length).IsEqualTo(names.Length);

        foreach (var name in names)
        {
            var safeName = LibraryFileNames.Sanitize(name);

            await Assert.That(listed.Any(file => file == safeName)).IsTrue();
            await Assert.That(store.ReadFile(DocumentKey, safeName)).IsEqualTo("content:" + name);
        }

        foreach (var fileName in listed) store.DeleteFile(DocumentKey, fileName);

        await Assert.That(store.ListFiles(DocumentKey).Count).IsEqualTo(0);
    }

    [Test]
    public async Task FileName_SanitizeIsIdempotent_ForProjectFiles()
    {
        var store = new ProjectContextStore(_root);
        store.SaveFile(DocumentKey, "100% готово.md", "text");

        var listed = store.ListFiles(DocumentKey)[0].FileName;

        await Assert.That(LibraryFileNames.Sanitize(listed)).IsEqualTo(listed);
        await Assert.That(store.ReadFile(DocumentKey, LibraryFileNames.Sanitize(listed))).IsEqualTo("text");
    }

    [Test]
    public async Task TraversalDocumentKeyAndFileName_StayInsideProjectsRoot()
    {
        var store = new ProjectContextStore(_root);
        var documentKey = Path.Combine("..", "..", "escape");

        store.SaveFile(documentKey, "..", "content");

        var projectsDirectory = Path.GetFullPath(Path.Combine(_root, "Проекты"));
        var files = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);

        await Assert.That(files.Length).IsEqualTo(2);

        foreach (var file in files)
            await Assert.That(Path.GetFullPath(file).StartsWith(projectsDirectory, StringComparison.OrdinalIgnoreCase))
                .IsTrue();

        await Assert.That(store.ReadFile(documentKey, "..")).IsEqualTo("content");
        await Assert.That(store.ListFiles(documentKey)[0].FileName).IsEqualTo("untitled");
    }

    [Test]
    public async Task SaveFile_RefreshesAddedUtcToLastSaveTime()
    {
        var store = new ProjectContextStore(_root);

        store.SaveFile(DocumentKey, "notes.md", "first");
        var first = store.ListFiles(DocumentKey)[0].AddedUtc;

        await Task.Delay(50);
        store.SaveFile(DocumentKey, "notes.md", "second");
        var second = store.ListFiles(DocumentKey)[0].AddedUtc;

        await Assert.That(second > first).IsTrue();
    }

    [Test]
    public async Task AddFiles_MissingSource_ThrowsFileNotFoundException()
    {
        var store = new ProjectContextStore(_root);

        await Assert.That(() => store.AddFiles(DocumentKey, [Path.Combine(_sources, "missing.txt")]))
            .Throws<FileNotFoundException>();
    }

    [Test]
    public async Task ListFiles_NullFilesInIndex_ReturnsEmptyList()
    {
        var folder = Path.Combine(_root, "Проекты", LibraryNameExpectations.EncodeInvalid(DocumentKey));
        Directory.CreateDirectory(folder);
        File.WriteAllText(
            Path.Combine(folder, "context.json"),
            "{ \"version\": 1, \"files\": null }");

        var store = new ProjectContextStore(_root);

        await Assert.That(store.ListFiles(DocumentKey).Count).IsEqualTo(0);
    }
}
