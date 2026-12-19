using System;
using System.Collections.Generic;
using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     The result of reading a shared parameter file (ФОП): the parsed definitions and the encoding
///     diagnostic. Revit reads the file as ANSI (Windows-1251), so a UTF-encoded file loads its
///     parameter names into the project with broken characters.
/// </summary>
public sealed class SharedParameterFileReadResult
{
    /// <summary>
    ///     Creates the result. <paramref name="encodingIssue" /> is <see langword="null" /> when Revit
    ///     reads the file correctly.
    /// </summary>
    public SharedParameterFileReadResult(
        IReadOnlyList<SharedParameterDefinition> definitions,
        string? encodingIssue)
    {
        Definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        EncodingIssue = encodingIssue;
    }

    /// <summary>
    ///     The definitions parsed from the file. Names are decoded by the plugin itself, so they read
    ///     correctly even when Revit would read the file differently.
    /// </summary>
    public IReadOnlyList<SharedParameterDefinition> Definitions { get; }

    /// <summary>
    ///     Why Revit would read the file incorrectly, or <see langword="null" /> when the file is ANSI,
    ///     pure ASCII, or holds no definitions (an empty or BOM-only file).
    /// </summary>
    public string? EncodingIssue { get; }
}
