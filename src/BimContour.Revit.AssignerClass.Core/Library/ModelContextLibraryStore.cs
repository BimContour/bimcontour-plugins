using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Library;

/// <summary>
///     The shared library of model context files: <c>Контексты моделей/</c> in the library root holds
///     one generated markdown file per model, named after the document it was built from. Unlike
///     <see cref="ProjectContextStore" />, which keeps a per-document copy, this folder is shared by
///     every document: the rules generated in one model are attached to the others from here.
/// </summary>
public sealed class ModelContextLibraryStore
{
    private readonly Func<string> _rootProvider;

    public ModelContextLibraryStore(string root)
        : this(ConstantRoot(root))
    {
    }

    /// <summary>
    ///     Creates the store over a root read on every call. The plugin passes the library path from
    ///     its settings, so changing the path takes effect without recreating the store.
    /// </summary>
    public ModelContextLibraryStore(Func<string> rootProvider)
    {
        _rootProvider = rootProvider ?? throw new ArgumentNullException(nameof(rootProvider));
    }

    /// <summary>The library root directory, read from the provider on every access.</summary>
    public string Root => _rootProvider();

    /// <summary>The shared folder that holds the model context files; shown in the panel as the place to manage them.</summary>
    public string DirectoryPath => Path.Combine(Root, AssignerLibraryLayout.ModelContextsDirectory);

    /// <summary>
    ///     Lists the files of the shared folder, newest first: the file just generated is the first
    ///     row, and a file the user dropped in manually is listed as well. A missing folder is an
    ///     empty library, not an error.
    /// </summary>
    public IReadOnlyList<ModelContextLibraryFile> ListFiles()
    {
        var directory = new DirectoryInfo(DirectoryPath);
        if (!directory.Exists) return Array.Empty<ModelContextLibraryFile>();

        return directory
            .EnumerateFiles()
            .Select(file => new ModelContextLibraryFile(file.Name, file.LastWriteTimeUtc, file.Length))
            .OrderByDescending(file => file.ModifiedUtc)
            .ThenBy(file => file.FileName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(file => file.FileName, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Whether the library already has a file with the given name.</summary>
    public bool Exists(string fileName) => File.Exists(FilePath(fileName));

    /// <summary>
    ///     The full path of a library file; the attach action copies it into the project context of a
    ///     document, the same way «Добавить файлы…» copies a picked file.
    /// </summary>
    public string FilePath(string fileName) => Path.Combine(DirectoryPath, ValidateFileName(fileName));

    /// <summary>
    ///     Writes the generated file into the shared folder, creating it on first use and replacing a
    ///     file with the same name: the name is the document title, so the next generation of the same
    ///     model rewrites its rules instead of piling copies up.
    /// </summary>
    /// <exception cref="ArgumentException">The name is not a plain file component.</exception>
    public void SaveFile(string fileName, string content)
    {
        if (content is null) throw new ArgumentNullException(nameof(content));

        var path = FilePath(fileName);
        Directory.CreateDirectory(DirectoryPath);
        AtomicFile.WriteAllText(path, content);
    }

    /// <summary>
    ///     Rejects a name that is not a plain file component: the generator produces a safe name, and
    ///     a name with a separator or a rooted path must not escape the shared folder.
    /// </summary>
    private static string ValidateFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("File name is required", nameof(fileName));
        if (!string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
            throw new ArgumentException(
                $"Model context file name '{fileName}' must be a plain file name", nameof(fileName));

        return fileName;
    }

    private static Func<string> ConstantRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
            throw new ArgumentException("Library root is required", nameof(root));

        return () => root;
    }
}
