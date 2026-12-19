using System;
using System.Globalization;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     One row of the shared «Контексты моделей» list: a generated rules file or a text file the user
///     dropped into the shared folder. The row is read-only; the panel copies the file into the project
///     context of the active document.
/// </summary>
public sealed class ModelContextLibraryFileViewModel
{
    public ModelContextLibraryFileViewModel(ModelContextLibraryFile file)
    {
        if (file is null) throw new ArgumentNullException(nameof(file));

        FileName = file.FileName;
        ModifiedUtc = file.ModifiedUtc;
        SizeBytes = file.SizeBytes;
    }

    /// <summary>The file name inside the shared model context folder; it is handed back to the store unchanged.</summary>
    public string FileName { get; }

    /// <summary>When the file was written, in UTC.</summary>
    public DateTime ModifiedUtc { get; }

    /// <summary>The size of the file in bytes.</summary>
    public long SizeBytes { get; }

    /// <summary>The write time in local time, for the list.</summary>
    public string ModifiedText => ModifiedUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.CurrentCulture);

    /// <summary>The size and the write time in one line; the size tells how much of the prompt the file will take.</summary>
    public string InfoText => SizeText + " · " + ModifiedText;

    private string SizeText => SizeBytes < 1024
        ? SizeBytes.ToString(CultureInfo.CurrentCulture) + " Б"
        : (SizeBytes / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " КБ";
}
