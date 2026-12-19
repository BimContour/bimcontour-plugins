using System;
using System.Collections.Generic;
using System.IO;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Library;

/// <summary>
///     A directory-backed store of classifier code sets. Every set is one JSON file under
///     <c>Коды/</c>; saving a set overwrites the file with the same name.
/// </summary>
public sealed class CodeLibraryStore
{
    private readonly Func<string> _rootProvider;

    public CodeLibraryStore(string root)
        : this(ConstantRoot(root))
    {
    }

    /// <summary>
    ///     Creates the store over a root read on every call. The plugin passes the library path
    ///     from its settings, so changing the path takes effect without recreating the store.
    /// </summary>
    public CodeLibraryStore(Func<string> rootProvider)
    {
        _rootProvider = rootProvider ?? throw new ArgumentNullException(nameof(rootProvider));
    }

    /// <summary>The library root directory, read from the provider on every access.</summary>
    public string Root => _rootProvider();

    /// <summary>The directory the saved code sets live in, read from the provider on every access.</summary>
    public string DirectoryPath => Path.Combine(Root, AssignerLibraryLayout.CodesDirectory);

    /// <summary>Creates the code directory when it does not exist. The call is idempotent.</summary>
    public void EnsureLayout()
    {
        Directory.CreateDirectory(DirectoryPath);
    }

    /// <summary>Lists the saved set names, sorted case-insensitively.</summary>
    public IReadOnlyList<string> ListNames()
    {
        return LibraryFileNames.ListJsonNames(DirectoryPath);
    }

    /// <summary>
    ///     Whether a set with the given name exists. The lookup goes through the same sanitized
    ///     path as <see cref="Save" />, so a raw name and its already-encoded form are equivalent.
    /// </summary>
    public bool Exists(string name)
    {
        return File.Exists(PathFor(name));
    }

    /// <summary>Writes the set to <c>Коды/&lt;name&gt;.json</c>, overwriting an existing file.</summary>
    public void Save(string name, IReadOnlyList<CodeEntry> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));

        var path = PathFor(name);
        Directory.CreateDirectory(DirectoryPath);

        var dto = new CodeFileDto
        {
            Version = AssignerJson.CurrentVersion,
            Codes = entries
        };

        AtomicFile.WriteAllText(path, AssignerJson.Serialize(dto));
    }

    /// <summary>Reads the set with the given name.</summary>
    /// <exception cref="FileNotFoundException">No file with that name exists.</exception>
    public IReadOnlyList<CodeEntry> Read(string name)
    {
        var path = PathFor(name);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Code library file '{name}' was not found", path);

        var dto = AssignerJson.Deserialize<CodeFileDto>(File.ReadAllText(path), $"Code library file '{name}'");
        return dto.Codes ?? Array.Empty<CodeEntry>();
    }

    /// <summary>Deletes the set with the given name.</summary>
    /// <exception cref="FileNotFoundException">No file with that name exists.</exception>
    public void Delete(string name)
    {
        var path = PathFor(name);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Code library file '{name}' was not found", path);

        File.Delete(path);
    }

    /// <summary>
    ///     Renames the set: the file is moved to the new name without rewriting its content. A rename
    ///     whose old and new names map to the same file is a no-op.
    /// </summary>
    /// <exception cref="FileNotFoundException">No file with the old name exists.</exception>
    /// <exception cref="IOException">A file with the new name already exists.</exception>
    public void Rename(string name, string newName)
    {
        var oldPath = PathFor(name);
        if (!File.Exists(oldPath))
            throw new FileNotFoundException($"Code library file '{name}' was not found", oldPath);

        var newPath = PathFor(newName);
        if (string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase)) return;

        if (File.Exists(newPath))
            throw new IOException($"Code library file '{newName}' already exists: {newPath}");

        Directory.CreateDirectory(DirectoryPath);
        File.Move(oldPath, newPath);
    }

    private string PathFor(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Library name is required", nameof(name));

        return Path.Combine(DirectoryPath, LibraryFileNames.Sanitize(name) + LibraryFileNames.Extension);
    }

    private static Func<string> ConstantRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
            throw new ArgumentException("Library root is required", nameof(root));

        return () => root;
    }
}
