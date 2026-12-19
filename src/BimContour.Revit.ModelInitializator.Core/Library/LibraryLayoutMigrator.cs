using System;
using System.Collections.Generic;
using System.IO;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     Migrates the legacy library folders (<c>schedules</c>, <c>views</c>, <c>viewTemplates</c>) to
///     their current names. Idempotent: folders that were already migrated are left untouched, so the
///     migration can run on every library access.
/// </summary>
public static class LibraryLayoutMigrator
{
    /// <summary>
    ///     Moves or merges every legacy folder under <paramref name="libraryRoot" /> into its current
    ///     counterpart. Returns messages for the problems met on the way; a file that could not be
    ///     moved stays in place and is retried on the next run.
    /// </summary>
    public static IReadOnlyList<string> Migrate(string libraryRoot)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(libraryRoot)) return errors;

        foreach (var (legacy, current) in LibraryLayout.Pairs)
        {
            var legacyPath = Path.Combine(libraryRoot, legacy);
            var currentPath = Path.Combine(libraryRoot, current);

            try
            {
                if (File.Exists(legacyPath))
                {
                    errors.Add($"Не удалось перенести папку «{legacyPath}»: путь занят файлом.");
                    continue;
                }

                if (!Directory.Exists(legacyPath)) continue;

                if (!Directory.Exists(currentPath))
                {
                    Directory.Move(legacyPath, currentPath);
                    continue;
                }

                Merge(legacyPath, currentPath, errors);
            }
            catch (Exception exception)
            {
                errors.Add($"Не удалось перенести папку «{legacyPath}»: {exception.Message}");
            }
        }

        return errors;
    }

    private static void Merge(string source, string target, List<string> errors)
    {
        Directory.CreateDirectory(target);

        foreach (var file in Directory.GetFiles(source))
        {
            try
            {
                File.Move(file, UniqueFilePath(target, Path.GetFileName(file)));
            }
            catch (Exception exception)
            {
                errors.Add($"Не удалось перенести файл «{file}»: {exception.Message}");
            }
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            try
            {
                Merge(directory, MirrorDirectory(target, Path.GetFileName(directory)), errors);
            }
            catch (Exception exception)
            {
                errors.Add($"Не удалось перенести папку «{directory}»: {exception.Message}");
            }
        }

        DeleteIfEmpty(source, errors);
    }

    private static string UniqueFilePath(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        var baseName = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        var index = 2;
        while (File.Exists(path) || Directory.Exists(path))
        {
            path = Path.Combine(directory, baseName + " (" + index + ")" + extension);
            index++;
        }

        return path;
    }

    private static string MirrorDirectory(string parent, string name)
    {
        foreach (var existing in Directory.GetDirectories(parent))
        {
            if (string.Equals(Path.GetFileName(existing), name, StringComparison.OrdinalIgnoreCase))
                return existing;
        }

        return Path.Combine(parent, name);
    }

    private static void DeleteIfEmpty(string directory, List<string> errors)
    {
        try
        {
            if (Directory.GetFileSystemEntries(directory).Length > 0) return;
            Directory.Delete(directory);
        }
        catch (Exception exception)
        {
            errors.Add($"Не удалось удалить освободившуюся папку «{directory}»: {exception.Message}");
        }
    }
}
