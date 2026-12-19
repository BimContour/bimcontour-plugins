using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Assembles the «Контекст проекта» text for the prompt. The built-in rules come first, then
///     the document's own context files sorted by name, so the prompt order is stable and the shared
///     prefix (the rules) is not cut at the context length limit. Both prompt consumers — the code
///     assignment pipeline and the position-description fill — use this composer, so they cannot
///     diverge.
/// </summary>
public static class ProjectContextComposer
{
    /// <summary>
    ///     Builds the prepared context text (see <see cref="PromptBuilder.PrepareProjectContext" />)
    ///     from the built-in rules and the user files. Returns <see langword="null" /> when neither
    ///     is present.
    /// </summary>
    /// <param name="userFiles">The context files of the document with their already read content.</param>
    /// <param name="includeDefaults">
    ///     Whether the built-in rules precede the user files. The rules always participate for the
    ///     code assignment; the switch keeps the composer usable without them.
    /// </param>
    public static string? Compose(
        IEnumerable<(string FileName, string? Content)>? userFiles,
        bool includeDefaults = true)
    {
        var parts = new List<string>();

        if (includeDefaults) parts.Add(ProjectContextDefaults.PromptSection);

        if (userFiles is not null)
        {
            foreach (var (fileName, content) in userFiles
                         .Where(file => !string.IsNullOrWhiteSpace(file.FileName) && file.Content is not null)
                         .OrderBy(file => file.FileName, StringComparer.Ordinal))
            {
                parts.Add($"=== {fileName} ===\n{content}");
            }
        }

        return parts.Count == 0
            ? null
            : PromptBuilder.PrepareProjectContext(string.Join("\n", parts));
    }
}
