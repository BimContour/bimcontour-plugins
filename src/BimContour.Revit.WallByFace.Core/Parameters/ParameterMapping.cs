using System;

namespace BimContour.Revit.WallByFace.Core.Parameters;

/// <summary>
///     One row of the parameter transfer: the name of the parameter of the source element and the name of
///     the parameter of the created element the value is written to. A mapping with an empty target name
///     copies the parameter to the same-named parameter, so the settings file stays short for the common
///     case.
/// </summary>
public sealed class ParameterMapping
{
    /// <summary>Creates an empty mapping for the settings serializer.</summary>
    public ParameterMapping()
    {
    }

    /// <summary>Creates a mapping.</summary>
    /// <param name="sourceName">The name of the parameter of the source element.</param>
    /// <param name="targetName">The name of the parameter of the created element; empty means the source name.</param>
    public ParameterMapping(string sourceName, string targetName = "")
    {
        SourceName = sourceName ?? string.Empty;
        TargetName = targetName ?? string.Empty;
    }

    /// <summary>The name of the parameter of the source element.</summary>
    public string SourceName { get; set; } = string.Empty;

    /// <summary>The name of the parameter of the created element; empty means the source name.</summary>
    public string TargetName { get; set; } = string.Empty;

    /// <summary>The effective target name: the target name, or the source name when it is empty.</summary>
    public string EffectiveTargetName =>
        string.IsNullOrWhiteSpace(TargetName) ? SourceName : TargetName;
}
