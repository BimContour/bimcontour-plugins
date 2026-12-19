using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Library;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     The context half of the assignment pipeline: reads the per-document project context once,
///     prepends the built-in rules and derives the cache version from the very text that reaches
///     the prompt.
/// </summary>
public sealed partial class AssignmentPipelineService
{
    /// <summary>
    ///     Reads the document's context files exactly once and returns the prompt text together
    ///     with its version. Runs off the UI thread. The built-in rules always participate, so the
    ///     context is never <see langword="null" />.
    /// </summary>
    private (string? ProjectContext, string Version) LoadContext(
        string documentKey,
        IReadOnlyList<ClassifierPosition> positions,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The composer sorts the files: the prompt (and the cache version) does not depend on the
        // order the files were added in.
        var files = _contextStore.ListFiles(documentKey);

        var projectContext = BuildProjectContext(documentKey, files, cancellationToken);
        return (projectContext, ProjectContextVersion.Compute(documentKey, positions, projectContext));
    }

    /// <summary>
    ///     Reads the context files of the document and merges them with the built-in rules through
    ///     the shared composer, so the pipeline and the «Позиции» tab assemble the same text.
    /// </summary>
    private string? BuildProjectContext(
        string documentKey,
        IReadOnlyList<ProjectContextFile> files,
        CancellationToken cancellationToken)
    {
        var parts = new List<(string FileName, string? Content)>(files.Count);

        foreach (var file in files)
        {
            var content = ReadFileContent(documentKey, file, cancellationToken);
            if (content is not null) parts.Add((file.FileName, content));
        }

        return ProjectContextComposer.Compose(parts);
    }

    /// <summary>
    ///     Reads one context file exactly once; the same text feeds both the prompt and the version
    ///     hash, so the version cannot disagree with what the model sees. Returns
    ///     <see langword="null" /> when the file disappeared and the rest of the context still has
    ///     to reach the model.
    /// </summary>
    private string? ReadFileContent(
        string documentKey,
        ProjectContextFile file,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            return _contextStore.ReadFileHead(
                documentKey, file.FileName, PromptBuilder.MaxContextFileCharacters);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            _logger.LogWarning(
                exception,
                "AssignerClass: не удалось прочитать файл контекста «{File}».",
                file.FileName);
            return null;
        }
    }
}
