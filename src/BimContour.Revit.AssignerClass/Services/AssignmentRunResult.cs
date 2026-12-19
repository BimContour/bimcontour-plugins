using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     The outcome of one AI assignment run: one pair per instance of the classified types, plus the
///     counters of the elements that never reached the AI and the provider failure when the run failed.
///     The code is a type parameter, so the AI classifies types and the result carries every instance of
///     a classified type with the type's code — the preview and the write plan work with instances. A
///     run stopped by the user is a normal outcome: <see cref="WasStopped" /> is set and
///     <see cref="Assignments" /> holds what was classified before the stop.
/// </summary>
public sealed class AssignmentRunResult
{
    public AssignmentRunResult(
        IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> assignments,
        int skippedCount,
        string parameterName,
        string? error = null,
        string? documentKey = null,
        bool wasStopped = false,
        int processedCount = 0,
        int totalCount = 0,
        int unitCount = 0,
        int processedUnitCount = 0,
        int missingParameterCount = 0)
    {
        Assignments = assignments ?? throw new ArgumentNullException(nameof(assignments));
        SkippedCount = skippedCount;
        ParameterName = parameterName ?? string.Empty;
        Error = error;
        DocumentKey = documentKey;
        WasStopped = wasStopped;
        ProcessedCount = processedCount;
        TotalCount = totalCount;
        UnitCount = unitCount;
        ProcessedUnitCount = processedUnitCount;
        MissingParameterCount = missingParameterCount;
    }

    /// <summary>
    ///     Every instance of the classified types with the type's code, in the collected order. A
    ///     stopped run carries only the instances of the types whose batch had finished.
    /// </summary>
    public IReadOnlyList<(ElementDescriptor Descriptor, string? Code)> Assignments { get; }

    /// <summary>
    ///     How many collected elements were left out of the snapshot: unreadable or without a type.
    /// </summary>
    public int SkippedCount { get; }

    /// <summary>
    ///     How many collected elements were left out because their type has no writable code parameter.
    /// </summary>
    public int MissingParameterCount { get; }

    /// <summary>
    ///     The code parameter the run was made against. The write step uses it instead of the
    ///     current settings, so a parameter edited after the run cannot redirect the plan.
    /// </summary>
    public string ParameterName { get; }

    /// <summary>The provider failure message, or <see langword="null" /> when the run succeeded.</summary>
    public string? Error { get; }

    /// <summary>
    ///     The key of the document the run was made for. The preview remembers it, so the write
    ///     step never applies element ids to another open document.
    /// </summary>
    public string? DocumentKey { get; }

    /// <summary>
    ///     Whether the user stopped the run before it covered every eligible type. The classified
    ///     instances are still in <see cref="Assignments" /> and can be written.
    /// </summary>
    public bool WasStopped { get; }

    /// <summary>How many elements the AI classified before the run stopped.</summary>
    public int ProcessedCount { get; }

    /// <summary>How many eligible elements the run was to classify in total.</summary>
    public int TotalCount { get; }

    /// <summary>How many types the run covered.</summary>
    public int UnitCount { get; }

    /// <summary>How many types the AI classified before a stopped run ended.</summary>
    public int ProcessedUnitCount { get; }

    /// <summary>How many instances received a code.</summary>
    public int AssignedCount => Assignments.Count(item => item.Code is not null);

    /// <summary>How many eligible instances the AI left without a code.</summary>
    public int UnassignedCount => Assignments.Count - AssignedCount;
}
