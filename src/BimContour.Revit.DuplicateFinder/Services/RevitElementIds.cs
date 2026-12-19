namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     Builds Revit element ids from the plugin's <see cref="long" /> ids. Revit 2022/2023 carry ids
///     as int32 only, so a larger value cannot be resolved there and is skipped instead of being
///     truncated into a different element.
/// </summary>
internal static class RevitElementIds
{
    public static bool TryCreate(long value, out ElementId elementId)
    {
#if REVIT2024_OR_GREATER
        elementId = new ElementId(value);
        return true;
#else
        if (value > int.MaxValue)
        {
            elementId = ElementId.InvalidElementId;
            return false;
        }

        elementId = new ElementId((int)value);
        return true;
#endif
    }
}
