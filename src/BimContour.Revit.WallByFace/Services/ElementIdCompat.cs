using System;
using System.Globalization;
using Autodesk.Revit.DB;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Converts between the plugin's <see cref="long" /> element ids and Revit's
///     <see cref="ElementId" /> across the supported API versions. Revit 2024+ carries a 64-bit id;
///     older versions only hold an int32, so an id above <see cref="int.MaxValue" /> cannot be
///     resolved there and is reported instead of being silently truncated into another element.
/// </summary>
internal static class ElementIdCompat
{
    /// <summary>Reads the id of an element as a <see cref="long" /> on every supported version.</summary>
    public static long ToLong(ElementId? elementId)
    {
        if (elementId is null) return 0;

#if REVIT2024_OR_GREATER
        return elementId.Value;
#else
        return elementId.IntegerValue;
#endif
    }

    /// <summary>Tries to build an <see cref="ElementId" /> from a stored id; zero or negative ids fail.</summary>
    public static bool TryCreate(long value, out ElementId? elementId)
    {
        elementId = null;
        if (value <= 0) return false;

#if REVIT2024_OR_GREATER
        elementId = new ElementId(value);
        return true;
#else
        if (value > int.MaxValue) return false;

        elementId = new ElementId((int)value);
        return true;
#endif
    }

    /// <summary>Formats an id for the results table.</summary>
    public static string ToText(long value) => value.ToString(CultureInfo.InvariantCulture);
}
