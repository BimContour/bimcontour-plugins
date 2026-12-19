using System;
using System.IO;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementVolume.Services;

/// <summary>
///     Manages the temporary shared parameter file (ФОП) used to create the project parameter.
/// </summary>
/// <remarks>
///     Revit creates a project parameter only from a shared parameter definition, so the module gives
///     the application an empty file of its own for one definition creation and removes the file right
///     after the binding. The document keeps the definition (GUID and data type) in the parameter
///     binding, so the parameter works without the file; the document's own ФОП is never touched.
/// </remarks>
public sealed class ProjectParameterFileService
{
    /// <summary>The group the definition is created in inside the temporary file.</summary>
    public const string DefinitionGroup = "BimContour";

    private const string FileNamePrefix = "BimContour-ElementVolume-";

    private readonly ILogger<ProjectParameterFileService> _logger;

    /// <summary>Creates the service.</summary>
    public ProjectParameterFileService(ILogger<ProjectParameterFileService> logger) => _logger = logger;

    /// <summary>
    ///     Creates an empty shared parameter definition file and returns its path. Revit writes the
    ///     definition into it; the file is deleted after the binding.
    /// </summary>
    public string CreateTemporaryFile()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            FileNamePrefix + Guid.NewGuid().ToString("N") + ".txt");

        File.WriteAllBytes(path, Array.Empty<byte>());
        _logger.LogInformation("ElementVolume: создан временный файл определений параметра проекта «{Path}».", path);
        return path;
    }

    /// <summary>
    ///     Deletes the temporary definition file. A failure is logged and ignored: the document
    ///     binding does not depend on the file.
    /// </summary>
    /// <param name="path">The path returned by <see cref="CreateTemporaryFile" />.</param>
    public void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementVolume: не удалось удалить временный файл определений «{Path}».", path);
        }
    }
}
