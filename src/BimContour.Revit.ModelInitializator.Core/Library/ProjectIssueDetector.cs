using System;
using System.Collections.Generic;
using System.Text;
using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     Detects how the shared parameters present in a document diverge from their ФОП definitions.
///     Names compare case-insensitively; the data of the document arrives as plain values, so the
///     detector stays free of Revit types.
/// </summary>
public sealed class ProjectIssueDetector
{
    /// <summary>
    ///     Returns the issue of each definition. <paramref name="projectNamesByGuid" /> maps a shared
    ///     parameter's GUID to its name in the document; project parameters are absent from it.
    /// </summary>
    public IReadOnlyDictionary<Guid, ProjectParameterIssue> Detect(
        IReadOnlyList<SharedParameterDefinition> definitions,
        IReadOnlyDictionary<Guid, string> projectNamesByGuid)
    {
        if (definitions is null) throw new ArgumentNullException(nameof(definitions));
        if (projectNamesByGuid is null) throw new ArgumentNullException(nameof(projectNamesByGuid));

        var documentNames = new HashSet<string>(projectNamesByGuid.Values, StringComparer.OrdinalIgnoreCase);
        var issues = new Dictionary<Guid, ProjectParameterIssue>();
        foreach (var definition in definitions)
        {
            if (projectNamesByGuid.TryGetValue(definition.Guid, out var projectName))
            {
                if (string.Equals(projectName, definition.Name, StringComparison.OrdinalIgnoreCase)) continue;

                issues[definition.Guid] = IsMojibake(projectName, definition.Name)
                    ? new ProjectParameterIssue(ProjectIssueKind.NameDamaged)
                    : new ProjectParameterIssue(ProjectIssueKind.Renamed, projectName);
                continue;
            }

            if (documentNames.Contains(definition.Name))
                issues[definition.Guid] = new ProjectParameterIssue(ProjectIssueKind.GuidMismatch);
        }

        return issues;
    }

    /// <summary>
    ///     Whether the document name is the ФОП name's UTF-8 bytes read as ANSI (Windows-1251) — the
    ///     signature of a file Revit decoded with the wrong code page.
    /// </summary>
    private static bool IsMojibake(string projectName, string fopName)
    {
        var mojibake = SharedParameterFileEncoding.Ansi.GetString(Encoding.UTF8.GetBytes(fopName));
        return string.Equals(projectName, mojibake, StringComparison.Ordinal);
    }
}
