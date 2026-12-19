using System;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     What one automatic-exclusion pass did with the types the rules removed from the AI snapshot:
///     how many types and instances were excluded, how many types received the stub code «999» in this
///     pass, how many already carried it, and how many could not be written. The counts reach the
///     collection summary, so an element excluded by a rule never disappears silently.
/// </summary>
public sealed class AutoExclusionOutcome
{
    /// <summary>The pass found no types to exclude.</summary>
    public static AutoExclusionOutcome Empty { get; } = new(0, 0, 0, 0, 0);

    public AutoExclusionOutcome(
        int excludedTypes,
        int excludedInstances,
        int markedTypes,
        int alreadyStubTypes,
        int failedTypes)
    {
        ExcludedTypes = excludedTypes;
        ExcludedInstances = excludedInstances;
        MarkedTypes = markedTypes;
        AlreadyStubTypes = alreadyStubTypes;
        FailedTypes = failedTypes;
    }

    /// <summary>How many types the rules excluded from the classification.</summary>
    public int ExcludedTypes { get; }

    /// <summary>How many instances the excluded types cover.</summary>
    public int ExcludedInstances { get; }

    /// <summary>How many excluded types received the stub code in this pass.</summary>
    public int MarkedTypes { get; }

    /// <summary>How many excluded types already carried the stub code.</summary>
    public int AlreadyStubTypes { get; }

    /// <summary>How many excluded types the Revit layer failed to write.</summary>
    public int FailedTypes { get; }
}
