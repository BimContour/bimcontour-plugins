using Autodesk.Revit.DB;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     Version-neutral <see cref="ElementId" /> construction for the semantic-model matcher. Revit
///     2024 deprecated the <c>int</c> constructor in favour of <c>long</c>; a 64-bit id read from
///     Revit 2022/2023 can be negative (the API stores an id above <c>int.MaxValue</c> in a signed
///     long), so the branch follows the target year and narrows it back to its original int.
/// </summary>
internal static class ElementIdCompat
{
    /// <summary>Creates an element id from a 64-bit value, narrowing it for Revit 2022/2023.</summary>
    public static ElementId From(long id)
    {
#if REVIT2024_OR_GREATER
        return new ElementId(id);
#else
        return new ElementId(unchecked((int)id));
#endif
    }
}
