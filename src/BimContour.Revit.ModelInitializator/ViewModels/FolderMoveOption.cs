namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     One entry of a reference's «Переместить в папку» menu: an existing folder of the reference's
///     kind, the kind's root, or the «Новая папка…» action that creates a folder and moves the
///     reference into it right away.
/// </summary>
public sealed class FolderMoveOption
{
    public FolderMoveOption(string label, string? relativePath)
    {
        Label = label;
        RelativePath = relativePath;
    }

    /// <summary>
    ///     The entry text; for a real folder — its path relative to the kind's directory.
    /// </summary>
    public string Label { get; }

    /// <summary>
    ///     The target folder relative to the kind's directory (empty for the kind's root);
    ///     <see langword="null" /> marks the «Новая папка…» action.
    /// </summary>
    public string? RelativePath { get; }

    public bool IsCreateNew => RelativePath is null;
}
