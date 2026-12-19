using System;
using BimContour.Revit.FilterAssigner.Core.Definitions;

namespace BimContour.Revit.FilterAssigner.Models;

/// <summary>
///     The outcome of one preset inside a run: either the engine result, or the error that prevented
///     the preset from being applied at all. A batch run keeps the successful presets' results next to
///     the failed ones, so one unusable preset does not hide what the rest wrote.
/// </summary>
public sealed class PresetRunResult
{
    public PresetRunResult(string name, AssignmentResult? result, string? error)
    {
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Name is required", nameof(name))
            : name;
        Result = result;
        Error = error;
    }

    /// <summary>The user-visible name of the preset (or «Операция» for the assignment form).</summary>
    public string Name { get; }

    /// <summary>The engine result, or <see langword="null" /> when the preset failed before writing.</summary>
    public AssignmentResult? Result { get; }

    /// <summary>The failure message, or <see langword="null" /> when the preset was applied.</summary>
    public string? Error { get; }
}
