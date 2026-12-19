using System;

namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     A portable reference to a parameter, addressed by its display name. Name-based lookup is
///     universal across shared, built-in, instance and type parameters; GUID-based lookup is a later step.
/// </summary>
public sealed class ParameterRef
{
    public ParameterRef(string name)
    {
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Parameter name is required", nameof(name))
            : name;
    }

    public string Name { get; }
}
