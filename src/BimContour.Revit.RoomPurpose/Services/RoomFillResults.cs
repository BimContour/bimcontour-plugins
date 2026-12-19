using Autodesk.Revit.DB;
using BimContour.Revit.RoomPurpose.Core.Definitions;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     Builds the result rows of the fill for one element.
/// </summary>
internal static class RoomFillResults
{
    /// <summary>The parameter whose value fills the «Demo_Номер этажа» column of the results table.</summary>
    private const string FloorNumberParameterName = "Demo_Номер этажа";

    /// <summary>
    ///     Creates a result row: the element's id, category, a readable name — the instance name, or
    ///     the type's name when the instance has none — and the floor number parameter.
    /// </summary>
    public static ElementResult CreateResult(
        FamilyInstance element,
        ElementStatus status,
        string writtenValue,
        string source,
        string reason)
    {
        var name = string.IsNullOrWhiteSpace(element.Name)
            ? PurposeElementCatalogService.ResolveElementType(element)?.Name ?? string.Empty
            : element.Name;

        return new ElementResult(
            element.Id.ToLong(),
            element.Category?.Name ?? string.Empty,
            name,
            status,
            writtenValue,
            FloorNumberOf(element),
            source,
            reason);
    }

    /// <summary>
    ///     The element's «Demo_Номер этажа» parameter as text: the raw string for text parameters, the
    ///     formatted value for numbers; empty when the parameter is missing or has no value.
    /// </summary>
    private static string FloorNumberOf(FamilyInstance element)
    {
        var parameter = element.FindParameter(FloorNumberParameterName);
        if (parameter is null || !parameter.HasValue) return string.Empty;

        switch (parameter.StorageType)
        {
            case StorageType.String:
                return parameter.AsString();
            case StorageType.Integer:
            case StorageType.Double:
                return parameter.AsValueString();
            default:
                return string.Empty;
        }
    }
}
