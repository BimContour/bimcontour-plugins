namespace BimContour.Revit.ModelComparer.Models;

/// <summary>
///     One open project document as the model pickers show it: the key the comparison resolves the
///     document by, the title and the file path. A document that was not saved yet has no path and
///     therefore carries a hint in <see cref="DisplayName" /> — it cannot be activated from the list.
/// </summary>
public sealed class OpenDocumentInfo
{
    private const string NotSavedSuffix = " — не сохранён";

    /// <summary>Creates the document entry.</summary>
    /// <param name="key">The <c>DocumentIdentity.Key</c> of the document (path plus title).</param>
    /// <param name="title">The document title.</param>
    /// <param name="pathName">The document file path; empty for a document that was not saved yet.</param>
    public OpenDocumentInfo(string key, string title, string pathName)
    {
        Key = key ?? string.Empty;
        Title = title ?? string.Empty;
        PathName = pathName ?? string.Empty;
        DisplayName = PathName.Length == 0 ? Title + NotSavedSuffix : Title;
    }

    /// <summary>The <c>DocumentIdentity.Key</c> the comparison resolves the open document by.</summary>
    public string Key { get; }

    /// <summary>The document title.</summary>
    public string Title { get; }

    /// <summary>The document file path; empty for a document that was not saved yet.</summary>
    public string PathName { get; }

    /// <summary>
    ///     The text the model pickers show: the title, with a hint for a document that has no file
    ///     path yet.
    /// </summary>
    public string DisplayName { get; }

    /// <inheritdoc />
    public override string ToString() => DisplayName;
}
