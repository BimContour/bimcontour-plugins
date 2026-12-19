using System.Collections.Generic;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     The on-disk layout of the template library: the current folder names and their legacy
///     counterparts.
/// </summary>
public static class LibraryLayout
{
    /// <summary>
    ///     The library sub-directory that holds schedule references.
    /// </summary>
    public const string SchedulesDirectory = "Спецификации";

    /// <summary>
    ///     The library sub-directory that holds view references.
    /// </summary>
    public const string ViewsDirectory = "Виды";

    /// <summary>
    ///     The library sub-directory that holds view template references.
    /// </summary>
    public const string ViewTemplatesDirectory = "Шаблоны";

    /// <summary>
    ///     The library sub-directory that holds full template files (.rvt/.rte) the user loads
    ///     wholesale into a model.
    /// </summary>
    public const string TemplateFilesDirectory = "Файлы-шаблоны";

    /// <summary>
    ///     Legacy directory name to current directory name pairs.
    /// </summary>
    internal static readonly IReadOnlyList<(string Legacy, string Current)> Pairs = new[]
    {
        ("schedules", SchedulesDirectory),
        ("views", ViewsDirectory),
        ("viewTemplates", ViewTemplatesDirectory)
    };
}
