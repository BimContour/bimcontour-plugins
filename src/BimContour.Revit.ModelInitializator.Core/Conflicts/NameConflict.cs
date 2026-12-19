using System;
using System.Collections.Generic;
using BimContour.Revit.ModelInitializator.Core.Naming;

namespace BimContour.Revit.ModelInitializator.Core.Conflicts;

/// <summary>
///     Turns a name conflict and the user's resolution into a concrete decision.
/// </summary>
public sealed class NameConflict
{
    private readonly UniqueName _uniqueName = new UniqueName();

    /// <summary>
    ///     Resolves the conflict. Overwrite keeps the name and expects the caller to replace the
    ///     existing object, Skip suppresses creation, Duplicate produces a suffixed copy.
    /// </summary>
    public ConflictDecision Resolve(string name, ConflictResolution resolution, IEnumerable<string> existing)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required", nameof(name));

        return resolution switch
        {
            ConflictResolution.Overwrite => new ConflictDecision(true, name),
            ConflictResolution.Skip => new ConflictDecision(false, name),
            ConflictResolution.Duplicate => new ConflictDecision(true, _uniqueName.For(name, existing)),
            _ => throw new ArgumentOutOfRangeException(nameof(resolution))
        };
    }
}
