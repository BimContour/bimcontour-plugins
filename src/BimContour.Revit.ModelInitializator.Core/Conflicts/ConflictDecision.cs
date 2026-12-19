using System;

namespace BimContour.Revit.ModelInitializator.Core.Conflicts;

/// <summary>
///     The outcome of resolving a name conflict: whether to create the object and under which name.
/// </summary>
public sealed class ConflictDecision
{
    /// <summary>
    ///     Creates the decision. Fails fast on a missing name.
    /// </summary>
    public ConflictDecision(bool create, string name)
    {
        Create = create;
        Name = name ?? throw new ArgumentNullException(nameof(name));
    }

    public bool Create { get; }

    public string Name { get; }
}
