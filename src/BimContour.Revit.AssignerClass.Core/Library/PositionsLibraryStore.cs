using System;
using System.Collections.Generic;
using System.IO;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Library;

/// <summary>
///     A directory-backed store of classifier position sets. Every set is one JSON file under
///     <c>Контексты позиций/</c>; the file carries the set name alongside the rows.
/// </summary>
public sealed class PositionsLibraryStore
{
    private readonly Func<string> _rootProvider;

    public PositionsLibraryStore(string root)
        : this(ConstantRoot(root))
    {
    }

    /// <summary>
    ///     Creates the store over a root read on every call. The plugin passes the library path
    ///     from its settings, so changing the path takes effect without recreating the store.
    /// </summary>
    public PositionsLibraryStore(Func<string> rootProvider)
    {
        _rootProvider = rootProvider ?? throw new ArgumentNullException(nameof(rootProvider));
    }

    /// <summary>The library root directory, read from the provider on every access.</summary>
    public string Root => _rootProvider();

    private string DirectoryPath => Path.Combine(Root, AssignerLibraryLayout.PositionsDirectory);

    /// <summary>Creates the positions directory when it does not exist. The call is idempotent.</summary>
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

    /// <summary>Writes the set to <c>Контексты позиций/&lt;name&gt;.json</c>, overwriting an existing file.</summary>
    public void Save(string name, IReadOnlyList<ClassifierPosition> positions)
    {
        if (positions is null) throw new ArgumentNullException(nameof(positions));

        var path = PathFor(name);
        Directory.CreateDirectory(DirectoryPath);

        var dto = new PositionsFileDto
        {
            Version = AssignerJson.CurrentVersion,
            Name = name,
            Positions = positions
        };

        AtomicFile.WriteAllText(path, AssignerJson.Serialize(dto));
    }

    /// <summary>Reads the positions of the set with the given name.</summary>
    /// <exception cref="FileNotFoundException">No file with that name exists.</exception>
    public IReadOnlyList<ClassifierPosition> Read(string name)
    {
        var path = PathFor(name);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Positions library file '{name}' was not found", path);

        var dto = AssignerJson.Deserialize<PositionsFileDto>(File.ReadAllText(path), $"Positions library file '{name}'");
        return dto.Positions ?? Array.Empty<ClassifierPosition>();
    }

    /// <summary>Deletes the set with the given name.</summary>
    /// <exception cref="FileNotFoundException">No file with that name exists.</exception>
    public void Delete(string name)
    {
        var path = PathFor(name);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Positions library file '{name}' was not found", path);

        File.Delete(path);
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
