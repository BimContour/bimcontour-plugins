using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     The in-memory cache of assignments. The key hashes every descriptor field, the context
///     version, the model and the prompt version; a change in any of them misses the cache.
/// </summary>
public sealed class AiResultCache
{
    /// <summary>
    ///     The maximum number of assignments the cache holds. A long Revit session over many
    ///     documents must not grow it without bound; on overflow the whole cache is dropped, because
    ///     the cache is a speed-up, not a source of truth.
    /// </summary>
    public const int MaxEntries = 200_000;

    private readonly ConcurrentDictionary<string, string> codes = new(StringComparer.Ordinal);

    /// <summary>How many assignments the cache holds.</summary>
    public int Count => codes.Count;

    /// <summary>Builds the cache key of one descriptor for the given context version and model.</summary>
    public string BuildKey(ElementDescriptor descriptor, string contextVersion, string model)
    {
        if (descriptor is null) throw new ArgumentNullException(nameof(descriptor));

        var builder = new StringBuilder();
        Append(builder, descriptor.ElementId.ToString(CultureInfo.InvariantCulture));
        Append(builder, descriptor.TypeId);
        Append(builder, descriptor.TypeElementId.ToString(CultureInfo.InvariantCulture));
        Append(builder, descriptor.Category);
        Append(builder, descriptor.CategoryDisplayName);
        Append(builder, descriptor.FamilyName);
        Append(builder, descriptor.TypeName);
        Append(builder, descriptor.CurrentTypeCode ?? string.Empty);
        Append(builder, string.Join("\u001E", descriptor.Materials));
        Append(builder, descriptor.LevelName ?? string.Empty);
        Append(builder, descriptor.BoundingBoxDims);
        Append(builder, descriptor.HostName ?? string.Empty);
        Append(builder, descriptor.ElementName ?? string.Empty);
        Append(builder, descriptor.RoomNames ?? string.Empty);
        Append(builder, descriptor.ElevationAboveLevel ?? string.Empty);
        Append(builder, descriptor.Neighbours ?? string.Empty);
        Append(builder, descriptor.GeometrySummary ?? string.Empty);
        Append(builder, descriptor.StructureSummary ?? string.Empty);
        Append(builder, contextVersion ?? string.Empty);
        Append(builder, model ?? string.Empty);
        Append(builder, PromptBuilder.PromptVersion);

        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString()));

        var hex = new StringBuilder(hash.Length * 2);
        foreach (var value in hash) hex.Append(value.ToString("x2", CultureInfo.InvariantCulture));

        return hex.ToString();
    }

    /// <summary>Returns the cached code for the key.</summary>
    public bool TryGet(string key, out string code)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));

        var found = codes.TryGetValue(key, out var stored);
        code = stored ?? string.Empty;
        return found;
    }

    /// <summary>
    ///     Stores the assignment under the key, replacing an existing one. When the cache already
    ///     holds <see cref="MaxEntries" /> assignments, it is cleared first: a simple, predictable
    ///     bound instead of an eviction policy.
    /// </summary>
    public void Store(string key, string code)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (code is null) throw new ArgumentNullException(nameof(code));

        if (codes.Count >= MaxEntries) codes.Clear();

        codes[key] = code;
    }

    /// <summary>Drops every cached assignment.</summary>
    public void Clear()
    {
        codes.Clear();
    }

    private static void Append(StringBuilder builder, string value)
    {
        builder.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append('|');
    }
}
