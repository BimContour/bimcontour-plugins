using Autodesk.Revit.DB;

namespace BimContour.Revit.LinkedElementFinder.Services;

/// <summary>
///     Converts between the user's <see cref="long" /> element ids and Revit's <see cref="ElementId" />
///     across the supported API versions. Revit 2024+ carries a 64-bit id; older versions only hold an
///     int32, so an id above <see cref="int.MaxValue" /> cannot be resolved there and must be reported
///     instead of silently truncated into a different element.
/// </summary>
internal static class ElementIdCompat
{
    /// <summary>Tries to build an <see cref="ElementId" /> from a user-supplied id.</summary>
    public static bool TryCreate(long value, out ElementId? elementId, out string? error)
    {
        elementId = null;
        error = null;

        if (value <= 0)
        {
            error = "Id должен быть положительным числом.";
            return false;
        }

#if REVIT2024_OR_GREATER
        elementId = new ElementId(value);
        return true;
#else
        if (value > int.MaxValue)
        {
            error = "Id вне диапазона этой версии Revit (максимум " + int.MaxValue + ").";
            return false;
        }

        elementId = new ElementId((int)value);
        return true;
#endif
    }
}
