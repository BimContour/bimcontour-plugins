namespace BimContour.Revit.ElementLength.Core.Definitions;

/// <summary>
///     A model category of the document: its element id and display name. The id is what the
///     per-document settings store; the name is shown in the category lists.
/// </summary>
public sealed class CategoryIdentity
{
    public CategoryIdentity(long id, string name)
    {
        Id = id;
        Name = name ?? string.Empty;
    }

    public long Id { get; }

    public string Name { get; }
}
