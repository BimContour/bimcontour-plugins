using System;
using System.Collections.Generic;
using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Parameters;

/// <summary>
///     Compares the required parameters of one classifier code over the matched pairs of that code
///     and over the elements of the code that exist in one model only: the old model's values of a
///     pair come from its original side, the new model's ones from its modified side; a one-sided
///     element is read from the model it exists in.
/// </summary>
public sealed class RequiredParameterComparer
{
    /// <summary>
    ///     Compares the parameters of the given pairs; equivalent to the overload without one-sided
    ///     elements.
    /// </summary>
    /// <param name="code">The compared classifier code; the report carries it as is.</param>
    /// <param name="parameterNames">The required parameter names in the display (column) order.</param>
    /// <param name="pairs">The matched pairs of the code, in the display order; the rows keep that order.</param>
    /// <param name="originalValues">The parameter values of the old model, by element id.</param>
    /// <param name="modifiedValues">The parameter values of the new model, by element id.</param>
    /// <returns>The report with one row per pair, in the order of the pairs.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">The pair list contains <see langword="null" />.</exception>
    public ParameterComparisonReport Compare(
        string code,
        IReadOnlyList<string> parameterNames,
        IReadOnlyList<MatchedElementPair> pairs,
        IReadOnlyDictionary<long, ElementParameterValues> originalValues,
        IReadOnlyDictionary<long, ElementParameterValues> modifiedValues) =>
        Compare(
            code,
            parameterNames,
            pairs,
            Array.Empty<ComparisonRow>(),
            originalValues,
            modifiedValues);

    /// <summary>
    ///     Compares the parameters of the given pairs and of the one-sided elements: a pair without a
    ///     value snapshot or without a parameter entry is compared as empty values; the values are
    ///     compared ordinal after trim. A one-sided element carries its model's values as both sides,
    ///     so its row never counts as changed — the only existing model is the comparison target.
    /// </summary>
    /// <param name="code">The compared classifier code; the report carries it as is.</param>
    /// <param name="parameterNames">The required parameter names in the display (column) order.</param>
    /// <param name="pairs">The matched pairs of the code, in the display order; the pair rows keep that order.</param>
    /// <param name="oneSidedRows">
    ///     The elements of the code that exist in one model only, in the display order; their rows
    ///     follow the pair rows in that order.
    /// </param>
    /// <param name="originalValues">The parameter values of the old model, by element id.</param>
    /// <param name="modifiedValues">The parameter values of the new model, by element id.</param>
    /// <returns>The report with one row per pair and per one-sided element.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">
    ///     The pair list or the one-sided list contains <see langword="null" />, or a one-sided row
    ///     has both sides.
    /// </exception>
    public ParameterComparisonReport Compare(
        string code,
        IReadOnlyList<string> parameterNames,
        IReadOnlyList<MatchedElementPair> pairs,
        IReadOnlyList<ComparisonRow> oneSidedRows,
        IReadOnlyDictionary<long, ElementParameterValues> originalValues,
        IReadOnlyDictionary<long, ElementParameterValues> modifiedValues)
    {
        if (code is null) throw new ArgumentNullException(nameof(code));
        if (parameterNames is null) throw new ArgumentNullException(nameof(parameterNames));
        if (pairs is null) throw new ArgumentNullException(nameof(pairs));
        if (oneSidedRows is null) throw new ArgumentNullException(nameof(oneSidedRows));
        if (originalValues is null) throw new ArgumentNullException(nameof(originalValues));
        if (modifiedValues is null) throw new ArgumentNullException(nameof(modifiedValues));

        var rows = new List<ParameterComparisonRow>(pairs.Count + oneSidedRows.Count);
        foreach (var pair in pairs)
        {
            if (pair is null) throw new ArgumentException("The pair list must not contain null.", nameof(pairs));

            var original = Find(originalValues, pair.OriginalElementId);
            var modified = Find(modifiedValues, pair.ModifiedElementId);

            var values = new List<ParameterComparisonValue>(parameterNames.Count);
            foreach (var parameterName in parameterNames)
            {
                values.Add(new ParameterComparisonValue(
                    parameterName,
                    original?.ValueOf(parameterName),
                    modified?.ValueOf(parameterName)));
            }

            rows.Add(new ParameterComparisonRow(pair, values));
        }

        foreach (var oneSidedRow in oneSidedRows)
        {
            if (oneSidedRow is null)
                throw new ArgumentException("The one-sided row list must not contain null.", nameof(oneSidedRows));

            rows.Add(CreateOneSidedRow(oneSidedRow, parameterNames, originalValues, modifiedValues));
        }

        return new ParameterComparisonReport(code, parameterNames, rows);
    }

    /// <summary>
    ///     Builds the row of an element that exists in one model only: every parameter takes the value
    ///     of that model on both sides, so the row shows the value without a «было → стало» pair.
    /// </summary>
    private static ParameterComparisonRow CreateOneSidedRow(
        ComparisonRow row,
        IReadOnlyList<string> parameterNames,
        IReadOnlyDictionary<long, ElementParameterValues> originalValues,
        IReadOnlyDictionary<long, ElementParameterValues> modifiedValues)
    {
        var isOriginal = row.Kind == ComparisonRowKind.OnlyInOriginal;
        var elementId = (isOriginal ? row.OriginalElementId : row.ModifiedElementId) ?? 0;
        var source = Find(isOriginal ? originalValues : modifiedValues, elementId);

        var values = new List<ParameterComparisonValue>(parameterNames.Count);
        foreach (var parameterName in parameterNames)
        {
            var value = source?.ValueOf(parameterName);
            values.Add(new ParameterComparisonValue(parameterName, value, value));
        }

        return new ParameterComparisonRow(row, values);
    }

    private static ElementParameterValues? Find(
        IReadOnlyDictionary<long, ElementParameterValues> values,
        long elementId) => values.TryGetValue(elementId, out var found) ? found : null;
}
