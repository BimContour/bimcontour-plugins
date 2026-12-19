using System;
using System.Collections.Generic;

namespace BimContour.Revit.ModelInitializator.Core.Naming;

/// <summary>
///     Produces a unique name given a base name and the set of already-taken names.
///     Collisions receive a numeric suffix (<c>Name (2)</c>, <c>Name (3)</c>, …).
/// </summary>
public sealed class UniqueName
{
    /// <summary>
    ///     Returns the base name if free, otherwise the first suffixed name that is free.
    /// </summary>
    public string For(string baseName, IEnumerable<string> existing)
    {
        if (string.IsNullOrWhiteSpace(baseName)) throw new ArgumentException("Base name is required", nameof(baseName));

        var taken = new HashSet<string>(existing ?? throw new ArgumentNullException(nameof(existing)), StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(baseName)) return baseName;

        var index = 2;
        while (taken.Contains(baseName + " (" + index + ")")) index++;

        return baseName + " (" + index + ")";
    }
}
