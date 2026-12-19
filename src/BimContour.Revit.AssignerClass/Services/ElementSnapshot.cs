using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     The result of one snapshot pass over the document's element types: one entry per type whose code
///     parameter can be written, with the ids of its instances. A type that cannot receive a code is
///     left out — its elements would only produce rows that fail the write — and the counts of the
///     skipped elements keep that invisible reduction visible in the summary.
/// </summary>
public sealed class ElementSnapshot
{
    public ElementSnapshot(
        IReadOnlyList<ElementTypeSnapshot> types,
        int skippedCount,
        int missingParameterCount,
        IReadOnlyList<ExcludedTypeSnapshot>? excludedTypes = null)
    {
        Types = types ?? throw new ArgumentNullException(nameof(types));
        SkippedCount = skippedCount;
        MissingParameterCount = missingParameterCount;
        ExcludedTypes = excludedTypes ?? Array.Empty<ExcludedTypeSnapshot>();

        var instances = 0;
        foreach (var type in types) instances += type.InstanceCount;
        InstanceCount = instances;
    }

    /// <summary>The collected types, in the order their first instance was met.</summary>
    public IReadOnlyList<ElementTypeSnapshot> Types { get; }

    /// <summary>
    ///     The types the collection excluded automatically — openings, railing supports, finishing
    ///     built-ups, elements without geometry or location and types that already carry the stub
    ///     code. They are not classified: the collection writes the stub «999» into them, so they
    ///     reach neither the «Выбор» table nor the AI run.
    /// </summary>
    public IReadOnlyList<ExcludedTypeSnapshot> ExcludedTypes { get; }

    /// <summary>How many element instances the excluded types cover.</summary>
    public int ExcludedInstanceCount
    {
        get
        {
            var count = 0;
            foreach (var type in ExcludedTypes) count += type.InstanceCount;

            return count;
        }
    }

    /// <summary>How many elements the collected types cover.</summary>
    public int InstanceCount { get; }

    /// <summary>How many elements were skipped because they could not be read or have no resolvable type.</summary>
    public int SkippedCount { get; }

    /// <summary>
    ///     How many elements were skipped because their type has no writable text parameter for the
    ///     code: writing such a type could never succeed, so it is not shown at all.
    /// </summary>
    public int MissingParameterCount { get; }
}
