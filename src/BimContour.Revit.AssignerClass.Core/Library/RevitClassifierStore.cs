using System;
using System.IO;
using System.Text;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Export;

namespace BimContour.Revit.AssignerClass.Core.Library;

/// <summary>
///     Writes the Revit classification files built from code sets. Every set becomes one
///     <c>.txt</c> under <c>Классификаторы/</c>, named after the set; saving again overwrites the
///     file. A project pointed at that path keeps the same file name, so a regenerated set only
///     needs «Перезагрузить» in Revit's classification settings. The file is written as UTF-16 LE
///     with a byte-order mark — the encoding Revit reads assembly code files in.
/// </summary>
public sealed class RevitClassifierStore
{
    private readonly Func<string> _rootProvider;

    public RevitClassifierStore(string root)
        : this(ConstantRoot(root))
    {
    }

    /// <summary>
    ///     Creates the store over a root read on every call. The plugin passes the library path from
    ///     its settings, so changing the path takes effect without recreating the store.
    /// </summary>
    public RevitClassifierStore(Func<string> rootProvider)
    {
        _rootProvider = rootProvider ?? throw new ArgumentNullException(nameof(rootProvider));
    }

    /// <summary>The library root directory, read from the provider on every access.</summary>
    public string Root => _rootProvider();

    /// <summary>The directory the classification files live in, read on every access.</summary>
    public string DirectoryPath => Path.Combine(Root, AssignerLibraryLayout.ClassifiersDirectory);

    /// <summary>Creates the classification directory when it does not exist. Idempotent.</summary>
    public void EnsureLayout()
    {
        Directory.CreateDirectory(DirectoryPath);
    }

    /// <summary>The file the given set name maps to. The name is sanitized like a library name.</summary>
    /// <exception cref="ArgumentException"><paramref name="name" /> is empty.</exception>
    public string PathFor(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Classifier name is required", nameof(name));

        return Path.Combine(DirectoryPath, LibraryFileNames.SanitizeWithExtension(name, RevitClassifierFile.Extension));
    }

    /// <summary>Writes the set as a classification file; returns the full path of the file.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="tree" /> is <see langword="null" />.</exception>
    public string Save(string name, ClassifierTree tree)
    {
        if (tree is null) throw new ArgumentNullException(nameof(tree));

        var path = PathFor(name);
        Directory.CreateDirectory(DirectoryPath);

        // Revit reads the file as UTF-16 LE («Unicode» in Notepad) — the encoding Autodesk tells users
        // to save assembly code and keynote files in for non-ASCII text. A UTF-8 file opens fine in a
        // text editor but shows mojibake in the «Описание по классификатору» column.
        AtomicFile.WriteAllText(path, RevitClassifierFile.BuildText(tree), Encoding.Unicode);
        return path;
    }

    private static Func<string> ConstantRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
            throw new ArgumentException("Library root is required", nameof(root));

        return () => root;
    }
}
