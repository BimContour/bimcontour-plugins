using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using BimContour.Revit.ModelInitializator.Services;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Builds the folder tree of a reference-library tab from the flat reference list and the known
///     folder paths. The caller owns the collections; the builder only fills them.
/// </summary>
internal static class LibraryTreeBuilder
{
    /// <summary>
    ///     Clears and rebuilds the tab's tree; returns the number of leaves matching the search
    ///     filter, or <see langword="null" /> when no library path is configured (the counter then
    ///     keeps its previous value).
    /// </summary>
    public static int? RebuildTree(
        ObservableCollection<LibraryNodeViewModel> roots,
        IReadOnlyList<CoreDefs.TemplateKind> kinds,
        IReadOnlyList<LibraryItemViewModel> items,
        IReadOnlyDictionary<CoreDefs.TemplateKind, IReadOnlyList<string>> folders,
        string? libraryPath,
        string? searchText,
        LibraryViewModel owner)
    {
        roots.Clear();

        var filter = (searchText ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(libraryPath)) return null;

        var leafCount = 0;
        foreach (var kind in kinds)
        {
            var typeDir = NativeTemplateStore.TypeDirectory(kind);
            var absoluteRoot = Path.Combine(libraryPath, typeDir);
            var files = items.Where(item => item.Kind == kind).ToList();
            var kindFolders = folders.TryGetValue(kind, out var list) ? list : Array.Empty<string>();

            roots.Add(BuildTypeTree(typeDir, absoluteRoot, files, kindFolders, filter, owner));
            leafCount += files.Count(item => NameMatches(item.Name, filter));
        }

        return leafCount;
    }

    private static LibraryNodeViewModel BuildTypeTree(
        string typeDir,
        string absoluteRoot,
        IReadOnlyList<LibraryItemViewModel> files,
        IReadOnlyList<string> folders,
        string filter,
        LibraryViewModel owner)
    {
        var nodes = new Dictionary<string, LibraryNodeViewModel>(StringComparer.OrdinalIgnoreCase);
        var root = new LibraryNodeViewModel(typeDir, absoluteRoot, string.Empty) { Owner = owner, IsRoot = true };
        nodes[string.Empty] = root;

        foreach (var folder in folders)
            EnsureNode(nodes, Canonical(folder), absoluteRoot, owner);

        foreach (var item in files
                     .Where(item => NameMatches(item.Name, filter))
                     .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
        {
            var leaf = new LibraryNodeViewModel(item)
            {
                Owner = owner,
                MoveOptions = BuildMoveOptions(item, folders)
            };
            EnsureNode(nodes, Canonical(item.Folder), absoluteRoot, owner).Children.Add(leaf);
        }

        foreach (var node in nodes.Values)
            SortChildren(node);

        return root;
    }

    private static LibraryNodeViewModel EnsureNode(
        Dictionary<string, LibraryNodeViewModel> nodes,
        string canonical,
        string absoluteRoot,
        LibraryViewModel owner)
    {
        if (nodes.TryGetValue(canonical, out var existing)) return existing;

        var segments = Split(canonical);
        var parentCanonical = segments.Length <= 1
            ? string.Empty
            : string.Join("\\", segments.Take(segments.Length - 1));
        var parent = EnsureNode(nodes, parentCanonical, absoluteRoot, owner);

        var name = segments[segments.Length - 1];
        var absolute = Path.Combine(absoluteRoot, string.Join(Path.DirectorySeparatorChar.ToString(), segments));
        var node = new LibraryNodeViewModel(name, absolute, canonical) { Owner = owner };
        parent.Children.Add(node);
        nodes[canonical] = node;
        return node;
    }

    private static bool NameMatches(string name, string filter)
        => string.IsNullOrWhiteSpace(filter) || name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>
    ///     Builds the reference's «Переместить в папку» menu: the kind's root when the reference is in
    ///     a sub-folder, every other folder of the kind, and the «Новая папка…» action last.
    /// </summary>
    private static IReadOnlyList<FolderMoveOption> BuildMoveOptions(
        LibraryItemViewModel item,
        IReadOnlyList<string> kindFolders)
    {
        var options = new List<FolderMoveOption>();

        if (item.Folder.Length > 0)
            options.Add(new FolderMoveOption("Корень", string.Empty));

        foreach (var folder in kindFolders)
        {
            if (!string.Equals(folder, item.Folder, StringComparison.OrdinalIgnoreCase))
                options.Add(new FolderMoveOption(folder, folder));
        }

        options.Add(new FolderMoveOption("Новая папка…", null));
        return options;
    }

    private static string Canonical(string path) => string.Join("\\", Split(path));

    private static string[] Split(string path)
        => path.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);

    private static void SortChildren(LibraryNodeViewModel node)
    {
        var sorted = node.Children
            .OrderByDescending(child => child.IsFolder)
            .ThenBy(child => child.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        node.Children.Clear();
        foreach (var child in sorted) node.Children.Add(child);
    }
}
