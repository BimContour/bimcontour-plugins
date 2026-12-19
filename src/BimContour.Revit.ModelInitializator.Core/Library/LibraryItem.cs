using System;
using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     A template loaded from disk together with the path of its file.
/// </summary>
public sealed class LibraryItem
{
    /// <summary>
    ///     Creates the item. Fails fast on a missing template or an empty path.
    /// </summary>
    public LibraryItem(ModelTemplate template, string filePath)
    {
        Template = template ?? throw new ArgumentNullException(nameof(template));
        FilePath = string.IsNullOrWhiteSpace(filePath)
            ? throw new ArgumentException("File path is required", nameof(filePath))
            : filePath;
    }

    public ModelTemplate Template { get; }

    public string FilePath { get; }
}
