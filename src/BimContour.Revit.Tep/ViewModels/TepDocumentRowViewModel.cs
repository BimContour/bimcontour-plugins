using BimContour.Revit.Tep.Core.Model;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     One row of the «Источники» table: a document that took part in the last calculation — the
///     active document or a loaded Revit link — with its element and level counts.
/// </summary>
public sealed class TepDocumentRowViewModel
{
    /// <summary>Creates the row for one document of the model snapshot.</summary>
    /// <param name="document">The document description from the snapshot.</param>
    /// <param name="elementCount">The number of snapshot elements that belong to the document.</param>
    /// <param name="levelCount">The number of snapshot levels that belong to the document.</param>
    public TepDocumentRowViewModel(TepDocumentInfo document, int elementCount, int levelCount)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        IsLinked = document.IsLinked;
        KindText = document.IsLinked ? "Связь" : "Активный";
        Title = document.LinkName is null ? document.Title : document.LinkName + " (" + document.Title + ")";
        Path = document.Path;
        ElementCount = elementCount;
        LevelCount = levelCount;
    }

    /// <summary>Whether the document is a loaded Revit link.</summary>
    public bool IsLinked { get; }

    /// <summary>The «Активный/Связь» label of the document.</summary>
    public string KindText { get; }

    /// <summary>The document title; for a link — the link name followed by the document title.</summary>
    public string Title { get; }

    /// <summary>The full path of the model file.</summary>
    public string Path { get; }

    /// <summary>The number of model snapshot elements of the document.</summary>
    public int ElementCount { get; }

    /// <summary>The number of snapshot levels of the document.</summary>
    public int LevelCount { get; }
}
