using System;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>
///     One file of the shared model context folder: a generated rules file or a text file the user
///     dropped in there. The list serves the «Контексты моделей» panel, which attaches a file to the
///     context of the active document.
/// </summary>
public sealed class ModelContextLibraryFile
{
    public ModelContextLibraryFile(string fileName, DateTime modifiedUtc, long sizeBytes)
    {
        FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
        ModifiedUtc = modifiedUtc;
        SizeBytes = sizeBytes < 0 ? 0 : sizeBytes;
    }

    /// <summary>The file name inside the shared model context folder.</summary>
    public string FileName { get; }

    /// <summary>When the file was written, in UTC; the newest files are listed first.</summary>
    public DateTime ModifiedUtc { get; }

    /// <summary>The size of the file in bytes; the panel shows it as context-weight information.</summary>
    public long SizeBytes { get; }
}
