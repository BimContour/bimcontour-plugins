using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Library;

/// <summary>
///     Per-document project context on disk: <c>Проекты/&lt;documentKey&gt;/</c> holds the context
///     files and the <c>context.json</c> index with their add times. The document key is sanitized
///     into a folder name, so a document path never escapes the library root.
/// </summary>
public sealed class ProjectContextStore
{
    private const string IndexFileName = "context.json";

    private readonly Func<string> _rootProvider;

    public ProjectContextStore(string root)
        : this(ConstantRoot(root))
    {
    }

    /// <summary>
    ///     Creates the store over a root read on every call. The plugin passes the library path
    ///     from its settings, so changing the path takes effect without recreating the store.
    /// </summary>
    public ProjectContextStore(Func<string> rootProvider)
    {
        _rootProvider = rootProvider ?? throw new ArgumentNullException(nameof(rootProvider));
    }

    /// <summary>The library root directory, read from the provider on every access.</summary>
    public string Root => _rootProvider();

    private string DirectoryPath => Path.Combine(Root, AssignerLibraryLayout.ProjectsDirectory);

    /// <summary>Lists the context files of the document in their indexed order.</summary>
    public IReadOnlyList<ProjectContextFile> ListFiles(string documentKey)
    {
        return ReadIndex(FolderFor(documentKey)).Files;
    }

    /// <summary>Copies the source files into the document folder and records them in the index.</summary>
    /// <exception cref="FileNotFoundException">A source file does not exist.</exception>
    public void AddFiles(string documentKey, IEnumerable<string> sourcePaths)
    {
        if (sourcePaths is null) throw new ArgumentNullException(nameof(sourcePaths));

        var folder = FolderFor(documentKey);
        Directory.CreateDirectory(folder);

        var files = ReadIndex(folder).Files.ToList();

        foreach (var sourcePath in sourcePaths)
        {
            if (string.IsNullOrWhiteSpace(sourcePath))
                throw new ArgumentException("Source file path is required", nameof(sourcePaths));
            if (!File.Exists(sourcePath))
                throw new FileNotFoundException($"Source context file '{sourcePath}' was not found", sourcePath);

            var fileName = LibraryFileNames.Sanitize(Path.GetFileName(sourcePath));
            File.Copy(sourcePath, Path.Combine(folder, fileName), overwrite: true);
            Upsert(files, fileName);
        }

        WriteIndex(folder, files);
    }

    /// <summary>Reads the content of a context file.</summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public string ReadFile(string documentKey, string fileName)
    {
        var path = FilePath(documentKey, fileName);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Project context file '{fileName}' was not found", path);

        return File.ReadAllText(path);
    }

    /// <summary>
    ///     Reads at most <paramref name="maxCharacters" /> characters from the start of a context
    ///     file. The assignment pipeline uses it to keep an accidentally attached binary or an
    ///     enormous document from reaching the prompt; the text is read once and serves both the
    ///     prompt and the context version.
    /// </summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCharacters" /> is not positive.</exception>
    public string ReadFileHead(string documentKey, string fileName, int maxCharacters)
    {
        if (maxCharacters <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxCharacters));

        var path = FilePath(documentKey, fileName);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Project context file '{fileName}' was not found", path);

        using (var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
        {
            var buffer = new char[maxCharacters];
            var read = reader.ReadBlock(buffer, 0, maxCharacters);
            return new string(buffer, 0, read);
        }
    }

    /// <summary>Overwrites a context file and refreshes its index entry.</summary>
    public void SaveFile(string documentKey, string fileName, string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));

        var folder = FolderFor(documentKey);
        Directory.CreateDirectory(folder);

        var safeName = LibraryFileNames.Sanitize(fileName);
        AtomicFile.WriteAllText(Path.Combine(folder, safeName), content);

        var files = ReadIndex(folder).Files.ToList();
        Upsert(files, safeName);
        WriteIndex(folder, files);
    }

    /// <summary>Deletes a context file and its index entry.</summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public void DeleteFile(string documentKey, string fileName)
    {
        var folder = FolderFor(documentKey);
        var safeName = LibraryFileNames.Sanitize(fileName);
        var path = Path.Combine(folder, safeName);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Project context file '{fileName}' was not found", path);

        File.Delete(path);

        var files = ReadIndex(folder).Files
            .Where(file => !string.Equals(file.FileName, safeName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        WriteIndex(folder, files);
    }

    private static void Upsert(List<ProjectContextFile> files, string fileName)
    {
        var index = files.FindIndex(file => string.Equals(file.FileName, fileName, StringComparison.OrdinalIgnoreCase));
        var updated = new ProjectContextFile(fileName, DateTime.UtcNow);

        if (index >= 0)
            files[index] = updated;
        else
            files.Add(updated);
    }

    private static ProjectContextIndexDto ReadIndex(string folder)
    {
        var path = Path.Combine(folder, IndexFileName);
        if (!File.Exists(path))
            return new ProjectContextIndexDto { Version = AssignerJson.CurrentVersion };

        return AssignerJson.Deserialize<ProjectContextIndexDto>(File.ReadAllText(path), "Project context index");
    }

    private static void WriteIndex(string folder, IReadOnlyList<ProjectContextFile> files)
    {
        Directory.CreateDirectory(folder);

        var dto = new ProjectContextIndexDto
        {
            Version = AssignerJson.CurrentVersion,
            Files = files
        };

        AtomicFile.WriteAllText(Path.Combine(folder, IndexFileName), AssignerJson.Serialize(dto));
    }

    private string FolderFor(string documentKey)
    {
        if (string.IsNullOrWhiteSpace(documentKey))
            throw new ArgumentException("Document key is required", nameof(documentKey));

        return Path.Combine(DirectoryPath, LibraryFileNames.Sanitize(documentKey));
    }

    private string FilePath(string documentKey, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("File name is required", nameof(fileName));

        return Path.Combine(FolderFor(documentKey), LibraryFileNames.Sanitize(fileName));
    }

    private static Func<string> ConstantRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
            throw new ArgumentException("Library root is required", nameof(root));

        return () => root;
    }
}
