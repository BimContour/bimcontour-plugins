using System;
using System.Collections.Generic;
using System.IO;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Core.Serialization;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     A directory-backed store of legacy JSON templates. Schedules live in <c>Спецификации/</c>,
///     views in <c>Виды/</c>. Reading exists only for backward compatibility: templates are saved as
///     native <c>.rvt</c> files (see <c>NativeTemplateStore</c>).
/// </summary>
public sealed class TemplateLibrary
{
    private const string Extension = ".json";

    private readonly string _root;
    private readonly TemplateSerializer _serializer;

    /// <summary>
    ///     Creates the library. Fails fast on an empty root or a missing serializer.
    /// </summary>
    public TemplateLibrary(string root, TemplateSerializer serializer)
    {
        _root = string.IsNullOrWhiteSpace(root)
            ? throw new ArgumentException("Library root is required", nameof(root))
            : root;
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
    }

    /// <summary>
    ///     Loads every template from the library.
    /// </summary>
    public IReadOnlyList<LibraryItem> LoadAll()
    {
        var items = new List<LibraryItem>();
        Append(items, Path.Combine(_root, LibraryLayout.SchedulesDirectory));
        Append(items, Path.Combine(_root, LibraryLayout.ViewsDirectory));
        return items;
    }

    /// <summary>
    ///     Deletes the file at the given path if it exists.
    /// </summary>
    public void Delete(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("File path is required", nameof(filePath));

        if (File.Exists(filePath)) File.Delete(filePath);
    }

    private void Append(List<LibraryItem> items, string directory)
    {
        if (!Directory.Exists(directory)) return;

        foreach (var file in Directory.EnumerateFiles(directory, "*" + Extension))
        {
            var template = _serializer.Deserialize(File.ReadAllText(file));
            items.Add(new LibraryItem(template, file));
        }
    }
}
