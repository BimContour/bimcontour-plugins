using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BimContour.Revit.AssignerClass.Core.Tests.TestDoubles;

/// <summary>
///     Computes expected library file components independently of the internal sanitizer: invalid
///     characters come from <see cref="Path.GetInvalidFileNameChars" />, so the expectations are
///     platform-neutral.
/// </summary>
internal static class LibraryNameExpectations
{
    internal static string EncodeInvalid(string name)
    {
        var invalid = new HashSet<char>(Path.GetInvalidFileNameChars());
        var builder = new StringBuilder(name.Length);

        foreach (var character in name)
        {
            if (character != '%' && !invalid.Contains(character))
            {
                builder.Append(character);
                continue;
            }

            builder.Append('%').Append(((int)character).ToString("X2", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    internal static string LongName(string name)
    {
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(name));

        var suffix = new StringBuilder(8);
        for (var index = 0; index < 4; index++) suffix.Append(hash[index].ToString("x2", CultureInfo.InvariantCulture));

        // The whole component, hash included, must fit MaxComponentLength: 71 + "~" + 8 hex = 80.
        const int prefixLength = 80 - 1 - 8;
        return name.Substring(0, prefixLength) + "~" + suffix;
    }
}
