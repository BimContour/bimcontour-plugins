using System;
using System.IO;
using System.Text;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     The built-in «Правила назначения кодов по классификатору» document. It ships with the
///     plugin as an embedded resource of this assembly, is shown as a read-only first row of the
///     «Контекст проекта» tab and always precedes the document's own context files in the AI prompt.
/// </summary>
public static class ProjectContextDefaults
{
    /// <summary>The exact resource name: the root namespace plus the project-relative path.</summary>
    public const string ResourceName =
        "BimContour.Revit.AssignerClass.Core.Resources.DefaultProjectContext.md";

    /// <summary>The row caption on the tab and the section header in the prompt.</summary>
    public const string DisplayName = "Правила назначения кодов (по умолчанию)";

    /// <summary>
    ///     The normalized rules text: UTF-8, LF line endings, no byte-order mark, no trailing blank
    ///     lines. Eager initialization keeps the prompt and its cache version identical for every
    ///     consumer; the text never changes at runtime.
    /// </summary>
    public static string Content { get; } = Load();

    /// <summary>The rules as a project-context section: <c>=== name ===</c> plus the text.</summary>
    public static string PromptSection { get; } = $"=== {DisplayName} ===\n{Content}";

    /// <summary>
    ///     Normalizes the embedded text to the one form that reaches the prompt and its hash: LF
    ///     line endings without a byte-order mark and exactly one trailing newline.
    /// </summary>
    internal static string Normalize(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd() + "\n";

    private static string Load()
    {
        var assembly = typeof(ProjectContextDefaults).Assembly;

        using var stream = assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException(
                               $"Embedded resource '{ResourceName}' was not found in assembly " +
                               $"'{assembly.GetName().Name}'");
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        var text = reader.ReadToEnd();
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException("Built-in project context rules are empty");

        return Normalize(text);
    }
}
