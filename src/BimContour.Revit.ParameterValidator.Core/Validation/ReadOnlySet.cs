using System;
using System.Collections;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     Adapts a mutable <see cref="ISet{T}" /> to the netstandard2.0 <see cref="IReadOnlySet{T}" />
///     polyfill. Wraps the set without copying it; the caller must not mutate the set afterwards.
/// </summary>
internal sealed class ReadOnlySet<T> : IReadOnlySet<T>
{
    private readonly ISet<T> _items;

    internal ReadOnlySet(ISet<T> items)
    {
        _items = items ?? throw new ArgumentNullException(nameof(items));
    }

    public int Count => _items.Count;

    public bool Contains(T item) => _items.Contains(item);

    public bool IsProperSubsetOf(IEnumerable<T> other) => _items.IsProperSubsetOf(other);

    public bool IsProperSupersetOf(IEnumerable<T> other) => _items.IsProperSupersetOf(other);

    public bool IsSubsetOf(IEnumerable<T> other) => _items.IsSubsetOf(other);

    public bool IsSupersetOf(IEnumerable<T> other) => _items.IsSupersetOf(other);

    public bool Overlaps(IEnumerable<T> other) => _items.Overlaps(other);

    public bool SetEquals(IEnumerable<T> other) => _items.SetEquals(other);

    public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
