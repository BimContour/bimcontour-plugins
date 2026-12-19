using System;
using BimContour.Revit.StubCode.Core.Definitions;

namespace BimContour.Revit.StubCode.Core.Settings;

/// <summary>
///     The normalized settings of a run: the code parameter, the stub code and the overwrite mode.
///     Built by <see cref="Normalize" /> from the user input, so the domain never sees a blank
///     parameter name or an empty stub code.
/// </summary>
public sealed class StubCodeOptions
{
    /// <summary>Creates the options.</summary>
    /// <param name="parameterName">The name of the text type parameter holding the code.</param>
    /// <param name="stubCode">The stub code to write.</param>
    /// <param name="overwriteExisting">Whether a non-empty type code is overwritten with the stub code.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parameterName" /> or <paramref name="stubCode" /> is <see langword="null" />.</exception>
    public StubCodeOptions(string parameterName, string stubCode, bool overwriteExisting)
    {
        ParameterName = parameterName ?? throw new ArgumentNullException(nameof(parameterName));
        StubCode = stubCode ?? throw new ArgumentNullException(nameof(stubCode));
        OverwriteExisting = overwriteExisting;
    }

    /// <summary>The name of the text type parameter holding the code.</summary>
    public string ParameterName { get; }

    /// <summary>The stub code to write.</summary>
    public string StubCode { get; }

    /// <summary>Whether a non-empty type code is overwritten with the stub code.</summary>
    public bool OverwriteExisting { get; }

    /// <summary>The default options: «Код по классификатору», «999», overwrite off.</summary>
    /// <returns>The default options.</returns>
    public static StubCodeOptions CreateDefault() =>
        new(StubCodeDefaults.ParameterName, StubCodeDefaults.StubCode, false);

    /// <summary>Normalizes the user input: trims the values and falls back to the defaults.</summary>
    /// <param name="parameterName">The parameter name from the window; blank falls back to «Код по классификатору».</param>
    /// <param name="stubCode">The stub code from the window; trimmed, must not be empty.</param>
    /// <param name="overwriteExisting">Whether a non-empty type code is overwritten with the stub code.</param>
    /// <returns>The normalized options.</returns>
    /// <exception cref="ArgumentException"><paramref name="stubCode" /> is empty or whitespace.</exception>
    public static StubCodeOptions Normalize(string? parameterName, string? stubCode, bool overwriteExisting)
    {
        var normalizedParameterName = StubCodeDefaults.ParameterName;
        if (!string.IsNullOrWhiteSpace(parameterName)) normalizedParameterName = parameterName!.Trim();

        if (string.IsNullOrWhiteSpace(stubCode)) throw new ArgumentException("Код-заглушка не задан", nameof(stubCode));

        return new StubCodeOptions(normalizedParameterName, stubCode!.Trim(), overwriteExisting);
    }
}
