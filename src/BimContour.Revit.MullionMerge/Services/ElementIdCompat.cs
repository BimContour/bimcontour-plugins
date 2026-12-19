using System;
using System.Globalization;
using Autodesk.Revit.DB;

namespace BimContour.Revit.MullionMerge.Services;

/// <summary>Converts long element ids to Revit ids across the supported API versions.</summary>
internal static class ElementIdCompat
{
    public static long ToLong(ElementId? id)
    {
        if (id is null) return 0;
#if REVIT2024_OR_GREATER
        return id.Value;
#else
        return id.IntegerValue;
#endif
    }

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

    public static string ToText(long value) => value.ToString(CultureInfo.InvariantCulture);
}
