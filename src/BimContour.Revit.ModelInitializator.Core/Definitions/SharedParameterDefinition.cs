using System;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     A shared parameter definition read from a Revit shared parameter file (ФОП, <c>.txt</c>).
///     The data type is kept as the canonical file string (e.g. <c>LENGTH</c>, <c>TEXT</c>).
/// </summary>
public sealed class SharedParameterDefinition
{
    /// <summary>
    ///     Creates the definition. Fails fast on an empty GUID, name or data type.
    /// </summary>
    public SharedParameterDefinition(
        Guid guid,
        string name,
        string dataType,
        string dataCategory,
        string group,
        string description,
        bool visible = true,
        bool userModifiable = true)
    {
        Guid = guid == Guid.Empty
            ? throw new ArgumentException("Parameter GUID is required", nameof(guid))
            : guid;
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Parameter name is required", nameof(name))
            : name;
        DataType = string.IsNullOrWhiteSpace(dataType)
            ? throw new ArgumentException("Parameter data type is required", nameof(dataType))
            : dataType;
        DataCategory = dataCategory ?? string.Empty;
        Group = group ?? string.Empty;
        Description = description ?? string.Empty;
        Visible = visible;
        UserModifiable = userModifiable;
    }

    public Guid Guid { get; }

    public string Name { get; }

    public string DataType { get; }

    /// <summary>
    ///     The data category from the ФОП (non-empty mostly for family-type and key-schedule parameters).
    /// </summary>
    public string DataCategory { get; }

    public string Group { get; }

    public string Description { get; }

    /// <summary>
    ///     Whether the parameter is visible in the element properties (ФОП <c>VISIBLE</c>).
    /// </summary>
    public bool Visible { get; }

    /// <summary>
    ///     Whether the user can edit the parameter value (ФОП <c>USERMODIFIABLE</c>).
    /// </summary>
    public bool UserModifiable { get; }
}
