using Autodesk.Revit.DB;
using BimContour.Revit.SmartMarks.Core.Geometry;

namespace BimContour.Revit.SmartMarks.Services;

/// <summary>
///     Conversions between the Revit internal units (feet) and the millimetres used by the core
///     algorithms, plus the version-safe element id helpers. The core never references Revit; this is
///     the only place where units and ids cross the boundary.
/// </summary>
public static class RevitUnits
{
    /// <summary>Millimetres in one foot.</summary>
    public const double MillimetersPerFoot = 304.8;

    /// <summary>Converts a Revit length to millimetres.</summary>
    public static double ToMillimeters(double feet) => feet * MillimetersPerFoot;

    /// <summary>Converts millimetres to a Revit length.</summary>
    public static double ToFeet(double millimeters) => millimeters / MillimetersPerFoot;

    /// <summary>Converts a plan point in Revit feet to millimetres.</summary>
    public static PlanPoint ToMillimeters(XYZ point) =>
        new(ToMillimeters(point.X), ToMillimeters(point.Y));

    /// <summary>Converts a plan point in millimetres to Revit feet at the given Z.</summary>
    public static XYZ ToFeet(PlanPoint point, double z) =>
        new(ToFeet(point.X), ToFeet(point.Y), z);

    /// <summary>Converts an axis-aligned view bounding box to a plan rectangle in millimetres.</summary>
    public static PlanRect ToMillimetersRect(BoundingBoxXYZ box) =>
        new(ToMillimeters(box.Min.X), ToMillimeters(box.Min.Y),
            ToMillimeters(box.Max.X), ToMillimeters(box.Max.Y));

    /// <summary>The element id as a 64-bit value, safe on Revit 2022–2027.</summary>
    public static long ToLong(ElementId id)
    {
#if REVIT2024_OR_GREATER
        return id.Value;
#else
        return id.IntegerValue;
#endif
    }

    /// <summary>Builds an element id from a 64-bit value, safe on Revit 2022–2027.</summary>
    public static ElementId ToElementId(long value)
    {
#if REVIT2024_OR_GREATER
        return new ElementId(value);
#else
        return new ElementId((int)value);
#endif
    }

    /// <summary>The built-in category of a category, safe on Revit 2022–2027.</summary>
    public static BuiltInCategory ToBuiltInCategory(Category category)
    {
#if REVIT2024_OR_GREATER
        return (BuiltInCategory)(int)category.Id.Value;
#else
        return (BuiltInCategory)category.Id.IntegerValue;
#endif
    }
}
