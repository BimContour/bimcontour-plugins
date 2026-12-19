using System;
using System.Collections.Generic;
using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Parameters;

/// <summary>
///     One row of the «Параметры» table with its compared required parameters: either a matched
///     element pair of the compared models, or an element that exists in one model only. The values
///     come in the order of <see cref="ParameterComparisonReport.ParameterNames" />; a one-sided row
///     carries equal old and new values, because there is no other model to compare with — the row's
///     <see cref="OneSided" /> kind tells which side it belongs to.
/// </summary>
public sealed class ParameterComparisonRow
{
    /// <summary>Creates the compared row of one matched pair.</summary>
    /// <param name="pair">The matched element pair the values belong to.</param>
    /// <param name="values">The compared values, one per required parameter, in the parameter order.</param>
    /// <exception cref="ArgumentNullException">The pair or the value list is <see langword="null" />.</exception>
    public ParameterComparisonRow(MatchedElementPair pair, IReadOnlyList<ParameterComparisonValue> values)
    {
        Pair = pair ?? throw new ArgumentNullException(nameof(pair));
        Values = values ?? throw new ArgumentNullException(nameof(values));
        ChangedCount = CountChanged(values);
    }

    /// <summary>Creates the row of an element that exists in one model only.</summary>
    /// <param name="oneSided">The reported difference with a single existing side.</param>
    /// <param name="values">The values read from the existing model, one per required parameter.</param>
    /// <exception cref="ArgumentNullException">The difference or the value list is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">
    ///     The difference has both sides: it is not a one-sided element.
    /// </exception>
    public ParameterComparisonRow(ComparisonRow oneSided, IReadOnlyList<ParameterComparisonValue> values)
    {
        if (oneSided is null) throw new ArgumentNullException(nameof(oneSided));
        if (oneSided.Kind is not (ComparisonRowKind.OnlyInOriginal or ComparisonRowKind.OnlyInModified))
            throw new ArgumentException(
                "A one-sided parameter row needs an element that exists in one model only.",
                nameof(oneSided));

        OneSided = oneSided;
        Values = values ?? throw new ArgumentNullException(nameof(values));
        ChangedCount = CountChanged(values);
    }

    /// <summary>The matched element pair the values belong to; <see langword="null" /> for a one-sided row.</summary>
    public MatchedElementPair? Pair { get; }

    /// <summary>
    ///     The reported difference of an element that exists in one model only;
    ///     <see langword="null" /> for a matched pair.
    /// </summary>
    public ComparisonRow? OneSided { get; }

    /// <summary>The compared values, one per required parameter, in the parameter order.</summary>
    public IReadOnlyList<ParameterComparisonValue> Values { get; }

    /// <summary>Whether the row compares both models' values of a matched pair.</summary>
    public bool IsMatchedPair => Pair is not null;

    /// <summary>Whether the element exists in the old model only (it was removed in the new one).</summary>
    public bool IsOnlyInOriginal => OneSided?.Kind == ComparisonRowKind.OnlyInOriginal;

    /// <summary>Whether the element exists in the new model only (it was added).</summary>
    public bool IsOnlyInModified => OneSided?.Kind == ComparisonRowKind.OnlyInModified;

    /// <summary>
    ///     The element whose display fields the table shows: the new side of a matched pair, the only
    ///     side of a one-sided row.
    /// </summary>
    public ElementSnapshot DisplayElement => Pair?.Modified ?? OneSided!.Modified ?? OneSided!.Original!;

    /// <summary>The element id in the old model; <c>0</c> when the element exists in the new model only.</summary>
    public long OriginalElementId => Pair?.OriginalElementId ?? OneSided?.OriginalElementId ?? 0;

    /// <summary>The element id in the new model; <c>0</c> when the element exists in the old model only.</summary>
    public long ModifiedElementId => Pair?.ModifiedElementId ?? OneSided?.ModifiedElementId ?? 0;

    /// <summary>Whether at least one required parameter changed.</summary>
    public bool HasChanges => ChangedCount > 0;

    /// <summary>The number of required parameters that changed.</summary>
    public int ChangedCount { get; }

    private static int CountChanged(IReadOnlyList<ParameterComparisonValue> values)
    {
        var changedCount = 0;
        foreach (var value in values)
        {
            if (value is not null && value.IsChanged) changedCount++;
        }

        return changedCount;
    }
}
