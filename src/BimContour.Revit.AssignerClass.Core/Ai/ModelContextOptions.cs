using System;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     The limits of the generated model context file. The file reaches the project context of every AI
///     request, so it is capped three ways: the number of codes, the number of examples per code and
///     the total size. Whatever is cut is reported inside the file and through
///     <see cref="ModelContextFile.IsComplete" />, so a truncated file never looks complete.
/// </summary>
public sealed class ModelContextOptions
{
    /// <summary>The largest file the generator produces: the context shares the prompt with other files.</summary>
    public const int DefaultMaxCharacters = 40_000;

    /// <summary>How many codes the file documents before the rest is dropped.</summary>
    public const int DefaultMaxCodes = 300;

    /// <summary>How many family/type examples one code section lists.</summary>
    public const int DefaultMaxTypesPerCode = 10;

    /// <summary>The extension of the generated file: the rules are a markdown context document.</summary>
    public const string FileExtension = ".md";

    /// <summary>
    ///     The name the generated file is saved under when the document has no readable title. A
    ///     document with a title names the file after itself (see
    ///     <see cref="ModelContextBuilder.FileNameFor" />), so the rules of each model of the object
    ///     stay recognizable and a repeated generation replaces the same file instead of piling
    ///     copies up.
    /// </summary>
    public const string DefaultFileName = "Правила параметризации модели.md";

    public ModelContextOptions(
        int maxCharacters = DefaultMaxCharacters,
        int maxCodes = DefaultMaxCodes,
        int maxTypesPerCode = DefaultMaxTypesPerCode)
    {
        if (maxCharacters < 1)
            throw new ArgumentOutOfRangeException(nameof(maxCharacters), "The character limit must be positive");
        if (maxCodes < 1)
            throw new ArgumentOutOfRangeException(nameof(maxCodes), "The code limit must be positive");
        if (maxTypesPerCode < 1)
            throw new ArgumentOutOfRangeException(nameof(maxTypesPerCode), "The type limit must be positive");

        MaxCharacters = maxCharacters;
        MaxCodes = maxCodes;
        MaxTypesPerCode = maxTypesPerCode;
    }

    /// <summary>The largest content the generator produces, in characters.</summary>
    public int MaxCharacters { get; }

    /// <summary>How many codes may be documented.</summary>
    public int MaxCodes { get; }

    /// <summary>How many family/type examples one code section may list.</summary>
    public int MaxTypesPerCode { get; }
}
