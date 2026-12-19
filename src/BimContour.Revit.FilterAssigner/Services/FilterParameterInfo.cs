using System;
using Autodesk.Revit.DB;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     A parameter resolved for native filter compilation: its id, storage type, display unit and
///     data type (the spec used to parse unit-aware rule values).
/// </summary>
internal sealed class FilterParameterInfo
{
    public FilterParameterInfo(
        ElementId id,
        StorageType? storageType,
        ForgeTypeId? unitTypeId,
        ForgeTypeId? dataType)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        StorageType = storageType;
        UnitTypeId = unitTypeId;
        DataType = dataType;
    }

    public ElementId Id { get; }

    /// <summary>The storage type; <see langword="null" /> when only a shared definition was found.</summary>
    public StorageType? StorageType { get; }

    public ForgeTypeId? UnitTypeId { get; }

    /// <summary>The data type used for unit-aware parsing of rule values.</summary>
    public ForgeTypeId? DataType { get; }
}
