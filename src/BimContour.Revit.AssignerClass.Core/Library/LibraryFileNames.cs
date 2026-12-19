using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace BimContour.Revit.AssignerClass.Core.Library;

/// <summary>
///     File-system rules shared by the library stores: invalid name characters are percent-encoded,
///     Windows device names get an encoded leading underscore, over-long components are truncated with
///     a hash suffix, and only JSON files take part in name listings.
///     <para>
///         <see cref="Sanitize" /> is an idempotent fixed point: a name that already is a safe file
///         component (including a previously sanitized one, escapes and all) is returned unchanged.
///         Read and delete therefore accept the names returned by a listing without re-encoding them.
///     </para>
/// </summary>
internal static class LibraryFileNames
{
    internal const string Extension = ".json";

    internal const int MaxComponentLength = 80;

    private const int HashSuffixLength = 8;
    private const string FallbackName = "untitled";
    private const string ReservedPrefix = "%5F";

    private static readonly HashSet<char> InvalidChars = new(Path.GetInvalidFileNameChars());

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    ///     Maps a user-visible name to a file-system component. A safe component is returned as is, so
    ///     <c>Sanitize(Sanitize(name)) == Sanitize(name)</c>; anything else is percent-encoded (<c>%</c>
    ///     becomes <c>%25</c>, forbidden characters become <c>%XX</c>). The one ambiguity this
    ///     trade-off accepts is that a raw name looking exactly like an escape sequence is treated as
    ///     the already-encoded form.
    /// </summary>
    internal static string Sanitize(string name)
    {
        return IsSafeComponent(name) ? name : BuildComponent(name);
    }

    /// <summary>
    ///     Maps a user-visible name to a file component with the given extension. The stem is shortened
    ///     so the extension always fits <see cref="MaxComponentLength" />: a generated model context
    ///     file is attached under its listed name, and an entry that lost its <c>.md</c> suffix would
    ///     read as another file.
    /// </summary>
    internal static string SanitizeWithExtension(string name, string extension)
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        if (string.IsNullOrEmpty(extension))
            throw new ArgumentException("File extension is required", nameof(extension));

        var maxStemLength = MaxComponentLength - extension.Length;
        if (maxStemLength <= HashSuffixLength + 2)
            throw new ArgumentException("File extension is too long", nameof(extension));

        var stem = Sanitize(name);
        return stem.Length <= maxStemLength ? stem + extension : Truncate(stem, name, maxStemLength) + extension;
    }

    internal static IReadOnlyList<string> ListJsonNames(string directory)
    {
        if (!Directory.Exists(directory)) return Array.Empty<string>();

        return Directory.EnumerateFiles(directory, "*" + Extension)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => !string.IsNullOrEmpty(name))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }

    private static string BuildComponent(string name)
    {
        var builder = new StringBuilder(name.Length);

        foreach (var character in name)
        {
            if (character != '%' && !InvalidChars.Contains(character))
            {
                builder.Append(character);
                continue;
            }

            builder.Append('%').Append(((int)character).ToString("X2", CultureInfo.InvariantCulture));
        }

        var sanitized = builder.ToString().Trim().TrimEnd('.');

        // "." and ".." name the current and the parent directory.
        if (sanitized.Length == 0 || sanitized == "." || sanitized == "..") sanitized = FallbackName;

        // The prefix goes first: it may push an almost-limit reserved stem over the limit, and the
        // truncated result must stay below MaxComponentLength to remain a fixed point.
        if (IsReserved(sanitized)) sanitized = ReservedPrefix + sanitized;
        if (sanitized.Length > MaxComponentLength) sanitized = Truncate(sanitized, name);

        return sanitized;
    }

    private static bool IsSafeComponent(string name)
    {
        if (name.Length == 0 || name.Length > MaxComponentLength) return false;
        if (name != name.Trim() || name.EndsWith(".", StringComparison.Ordinal)) return false;
        if (name == "." || name == "..") return false;
        if (IsReserved(name)) return false;

        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            if (InvalidChars.Contains(character)) return false;
            if (character == '%' && !IsEncodedEscape(name, index)) return false;
        }

        // Path.GetFileName is checked last: on .NET Framework it throws for characters that are
        // already rejected by the loop above, so a name only reaches it after the invalid-char check.
        return string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal);
    }

    private static bool IsEncodedEscape(string name, int index)
    {
        return index + 2 < name.Length
               && IsUpperHexDigit(name[index + 1])
               && IsUpperHexDigit(name[index + 2]);
    }

    private static bool IsUpperHexDigit(char character)
    {
        return (character >= '0' && character <= '9') || (character >= 'A' && character <= 'F');
    }

    private static string Truncate(string sanitized, string originalName)
    {
        return Truncate(sanitized, originalName, MaxComponentLength);
    }

    private static string Truncate(string sanitized, string originalName, int maxLength)
    {
        var suffix = HashPrefix(originalName);
        var prefixLength = maxLength - 1 - HashSuffixLength;
        if (prefixLength <= 0) throw new ArgumentOutOfRangeException(nameof(maxLength));

        var prefix = sanitized.Substring(0, Math.Min(prefixLength, sanitized.Length));

        // Encoding is applied before truncation, so a '%' in the prefix always starts a three-character
        // escape: an escape cut by the limit is dropped instead of leaving a bare '%' behind.
        var lastPercent = prefix.LastIndexOf('%');
        if (lastPercent >= 0 && prefix.Length - lastPercent < 3) prefix = prefix.Substring(0, lastPercent);

        // The same boundary rule for a surrogate pair: a high surrogate without its low partner is
        // not a valid file name, so the pair is cut away instead of being split.
        if (prefix.Length > 0 && char.IsHighSurrogate(prefix[prefix.Length - 1]))
            prefix = prefix.Substring(0, prefix.Length - 1);

        return prefix + "~" + suffix;
    }

    private static string HashPrefix(string value)
    {
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(value));

        var hex = new StringBuilder(HashSuffixLength);
        for (var index = 0; index < HashSuffixLength / 2; index++)
            hex.Append(hash[index].ToString("x2", CultureInfo.InvariantCulture));

        return hex.ToString();
    }

    private static bool IsReserved(string component)
    {
        // Windows treats "NUL", "NUL.txt" and "NUL.tar.gz" as the same device name, and ignores
        // trailing spaces in the stem.
        var dot = component.IndexOf('.');
        var stem = (dot < 0 ? component : component.Substring(0, dot)).TrimEnd(' ');

        return ReservedNames.Contains(stem);
    }
}
