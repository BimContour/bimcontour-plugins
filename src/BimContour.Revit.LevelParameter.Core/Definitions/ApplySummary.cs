using System;
using System.Collections.Generic;

namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     The outcome of one fill run: how many elements received the value, were skipped or failed,
///     and whether the document (which carries the settings) was persisted.
/// </summary>
public sealed class ApplySummary
{
    public ApplySummary(
        int applied,
        int converted,
        int unchanged,
        int missingParameter,
        int readOnly,
        int failed,
        int missingLevels,
        int moved,
        int notConfigured,
        bool documentSaved,
        IReadOnlyList<ElementResult> elements,
        int undeterminedLevel,
        int excluded,
        int fallbackBelow)
    {
        AppliedCount = applied;
        ConvertedCount = converted;
        UnchangedCount = unchanged;
        MissingParameterCount = missingParameter;
        ReadOnlyCount = readOnly;
        FailedCount = failed;
        MissingLevelCount = missingLevels;
        MovedCount = moved;
        NotConfiguredCount = notConfigured;
        UndeterminedLevelCount = undeterminedLevel;
        ExcludedCount = excluded;
        FallbackBelowCount = fallbackBelow;
        DocumentSaved = documentSaved;
        Elements = elements ?? throw new ArgumentNullException(nameof(elements));
    }

    public int AppliedCount { get; }

    /// <summary>
    ///     How many elements received a value converted from text with units (e.g. «2100 мм»).
    /// </summary>
    public int ConvertedCount { get; }

    public int UnchangedCount { get; }

    public int MissingParameterCount { get; }

    public int ReadOnlyCount { get; }

    public int FailedCount { get; }

    public int MissingLevelCount { get; }

    /// <summary>
    ///     How many elements were successfully written with the value of their geometric level instead
    ///     of the level the model associates them with (their height band belongs to another level).
    /// </summary>
    public int MovedCount { get; }

    /// <summary>
    ///     How many elements' geometric level was not part of the fill and was replaced by the nearest
    ///     configured level below it. They are written with that level's value and appear in
    ///     <see cref="Elements" />.
    /// </summary>
    public int FallbackBelowCount { get; }

    /// <summary>
    ///     How many elements' geometric level was not part of the fill. They are left untouched and do
    ///     not appear in <see cref="Elements" /> — an unmarked level is out of scope, not an error.
    /// </summary>
    public int NotConfiguredCount { get; }

    /// <summary>
    ///     How many elements were skipped because their category is excluded by the «Кроме категорий»
    ///     setting. They do not appear in <see cref="Elements" />.
    /// </summary>
    public int ExcludedCount { get; }

    /// <summary>
    ///     How many elements' level could not be determined from their geometry and were left untouched.
    /// </summary>
    public int UndeterminedLevelCount { get; }

    /// <summary>
    ///     Whether the document was written to disk after the fill. When <see langword="false" />, the
    ///     settings still live in the open document and Revit's own save keeps them.
    /// </summary>
    public bool DocumentSaved { get; }

    /// <summary>
    ///     The per-element outcome of the run, in processing order; the results table shows them one
    ///     row per element.
    /// </summary>
    public IReadOnlyList<ElementResult> Elements { get; }
}
