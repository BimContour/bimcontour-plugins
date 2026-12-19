using System;
using System.Collections.Generic;

namespace System.Collections.Generic;

/// <summary>
///     The netstandard2.0 stand-in for <c>System.Collections.Generic.IReadOnlySet&lt;T&gt;</c>,
///     which the base class library gained in .NET 5. The validation contract exposes read-only sets,
///     so the type must be public and live in its usual namespace.
/// </summary>
/// <remarks>
///     On targets where the BCL already has this type (net8+ — the R25+ module builds, net10 — the
///     tests) writing <c>IReadOnlySet&lt;string&gt;</c> explicitly gives CS0433: the name exists in
///     both this assembly and the runtime. Consumer code must use <c>var</c>, <c>Contains</c> and
///     LINQ, never name the type.
/// </remarks>
/// <typeparam name="T">The type of the set items.</typeparam>
public interface IReadOnlySet<T> : IReadOnlyCollection<T>
{
    /// <summary>Determines whether the set contains the specified item.</summary>
    bool Contains(T item);

    /// <summary>Determines whether the set is a proper subset of the specified collection.</summary>
    bool IsProperSubsetOf(IEnumerable<T> other);

    /// <summary>Determines whether the set is a proper superset of the specified collection.</summary>
    bool IsProperSupersetOf(IEnumerable<T> other);

    /// <summary>Determines whether the set is a subset of the specified collection.</summary>
    bool IsSubsetOf(IEnumerable<T> other);

    /// <summary>Determines whether the set is a superset of the specified collection.</summary>
    bool IsSupersetOf(IEnumerable<T> other);

    /// <summary>Determines whether the set overlaps the specified collection.</summary>
    bool Overlaps(IEnumerable<T> other);

    /// <summary>Determines whether the set and the specified collection contain the same items.</summary>
    bool SetEquals(IEnumerable<T> other);
}
