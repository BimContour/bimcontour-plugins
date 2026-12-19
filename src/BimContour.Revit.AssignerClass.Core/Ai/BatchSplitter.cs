using System;
using System.Collections.Generic;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>Splits the element list into requests of a bounded size.</summary>
public static class BatchSplitter
{
    /// <summary>Splits <paramref name="items" /> into consecutive batches of at most <paramref name="batchSize" /> items.</summary>
    public static IReadOnlyList<IReadOnlyList<T>> Split<T>(IReadOnlyList<T> items, int batchSize)
    {
        if (items is null) throw new ArgumentNullException(nameof(items));
        if (batchSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(batchSize), batchSize, "Batch size must be positive");

        if (items.Count == 0) return Array.Empty<IReadOnlyList<T>>();

        var batches = new List<IReadOnlyList<T>>((items.Count + batchSize - 1) / batchSize);

        for (var start = 0; start < items.Count; start += batchSize)
        {
            var count = Math.Min(batchSize, items.Count - start);
            var batch = new List<T>(count);

            for (var index = 0; index < count; index++) batch.Add(items[start + index]);

            batches.Add(batch);
        }

        return batches;
    }
}
