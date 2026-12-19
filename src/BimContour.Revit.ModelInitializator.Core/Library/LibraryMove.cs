using System;
using System.IO;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     The rules of moving references and folders inside the template library: a reference may only
///     move within its own kind directory (<c>Виды</c> / <c>Спецификации</c> / <c>Шаблоны</c>), and a
///     folder may not be moved into itself or its own subtree.
/// </summary>
public static class LibraryMove
{
    /// <summary>
    ///     Whether the reference file may be moved into the target folder: both must live under the
    ///     same kind directory, and the file must not already be directly in the target folder.
    /// </summary>
    public static bool CanMoveFile(string filePath, string targetFolderPath, string libraryRoot)
    {
        var sourceFolder = Path.GetDirectoryName(filePath);
        return IsSameKind(sourceFolder, targetFolderPath, libraryRoot)
            && !PathEquals(sourceFolder, targetFolderPath);
    }

    /// <summary>
    ///     Whether the folder may be moved into the target folder: both must live under the same kind
    ///     directory, the target must not be the folder itself or its descendant, and the folder must
    ///     not already be directly in the target folder.
    /// </summary>
    public static bool CanMoveFolder(string sourceFolderPath, string targetFolderPath, string libraryRoot)
    {
        return IsSameKind(sourceFolderPath, targetFolderPath, libraryRoot)
            && !IsWithin(targetFolderPath, sourceFolderPath)
            && !PathEquals(Path.GetDirectoryName(sourceFolderPath), targetFolderPath);
    }

    /// <summary>
    ///     Whether <paramref name="path" /> is <paramref name="ancestor" /> itself or lies beneath it.
    /// </summary>
    public static bool IsWithin(string path, string ancestor)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(ancestor)) return false;

        var normalizedPath = TrimSeparators(path);
        var normalizedAncestor = TrimSeparators(ancestor);
        return string.Equals(normalizedPath, normalizedAncestor, StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith(normalizedAncestor + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith(normalizedAncestor + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSameKind(string? sourceFolderPath, string? targetFolderPath, string libraryRoot)
    {
        if (string.IsNullOrWhiteSpace(sourceFolderPath) || string.IsNullOrWhiteSpace(targetFolderPath))
            return false;

        var sourceKind = KindDirectory(sourceFolderPath!, libraryRoot);
        var targetKind = KindDirectory(targetFolderPath!, libraryRoot);
        return sourceKind is not null && string.Equals(sourceKind, targetKind, StringComparison.OrdinalIgnoreCase);
    }

    private static string? KindDirectory(string folderPath, string libraryRoot)
    {
        if (string.IsNullOrWhiteSpace(libraryRoot)) return null;

        var root = TrimSeparators(libraryRoot);
        var path = TrimSeparators(folderPath);
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith(root + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return null;

        var relative = path.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var separator = relative.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar });
        var name = separator < 0 ? relative : relative.Substring(0, separator);

        return name is LibraryLayout.SchedulesDirectory or LibraryLayout.ViewsDirectory or LibraryLayout.ViewTemplatesDirectory
            ? name
            : null;
    }

    private static bool PathEquals(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;

        return string.Equals(TrimSeparators(left!), TrimSeparators(right!), StringComparison.OrdinalIgnoreCase);
    }

    private static string TrimSeparators(string path)
        => path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
}
