namespace BimContour.Revit.ParameterManager.Services;

/// <summary>
///     A model category offered by the element filter builder: its portable <c>BuiltInCategory</c>
///     name and its localized display name.
/// </summary>
public sealed class CategoryOption
{
    public CategoryOption(string builtInName, string displayName)
    {
        BuiltInName = builtInName;
        DisplayName = displayName;
    }

    public string BuiltInName { get; }

    public string DisplayName { get; }
}
