using System;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     How a shared parameter in the document diverges from its ФОП definition.
/// </summary>
public enum ProjectIssueKind
{
    /// <summary>
    ///     The document holds the same GUID under a name produced by reading the ФОП in ANSI
    ///     (Windows-1251) — a wrongly encoded file.
    /// </summary>
    NameDamaged,

    /// <summary>The document holds the same GUID under another name — the parameter was renamed.</summary>
    Renamed,

    /// <summary>The document holds a shared parameter with the same name under another GUID.</summary>
    GuidMismatch
}

/// <summary>
///     A divergence between a ФОП parameter and the shared parameter present in the document.
/// </summary>
public sealed class ProjectParameterIssue
{
    /// <summary>
    ///     Creates the issue. <paramref name="projectName" /> is the document name of a renamed
    ///     parameter; other kinds leave it empty.
    /// </summary>
    public ProjectParameterIssue(ProjectIssueKind kind, string projectName = "")
    {
        Kind = kind;
        ProjectName = projectName ?? throw new ArgumentNullException(nameof(projectName));
    }

    public ProjectIssueKind Kind { get; }

    /// <summary>
    ///     The parameter name in the document when the issue carries it; empty otherwise.
    /// </summary>
    public string ProjectName { get; }
}
