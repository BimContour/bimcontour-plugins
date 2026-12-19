using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Computes the version of the project context that participates in the assignment cache key.
///     The version hashes the document key, the serialized positions and the already prepared
///     context text, so the built-in rules are covered automatically: an unchanged context keeps
///     its version and an edited one changes it exactly when the prompt changes.
/// </summary>
public static class ProjectContextVersion
{
    /// <summary>
    ///     Returns the SHA-256 hex digest of the document, the positions and the context text.
    ///     <paramref name="projectContext" /> may be <see langword="null" />: a document without
    ///     any context has its own version rather than throwing.
    /// </summary>
    public static string Compute(
        string documentKey,
        IReadOnlyList<ClassifierPosition> positions,
        string? projectContext)
    {
        if (documentKey is null) throw new ArgumentNullException(nameof(documentKey));
        if (positions is null) throw new ArgumentNullException(nameof(positions));

        var builder = new StringBuilder();
        builder.Append(documentKey).Append('|');
        builder.Append(AssignerJson.Serialize(positions)).Append('|');
        builder.Append(projectContext ?? string.Empty);

        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString()));

        var hex = new StringBuilder(hash.Length * 2);
        foreach (var value in hash) hex.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return hex.ToString();
    }
}
