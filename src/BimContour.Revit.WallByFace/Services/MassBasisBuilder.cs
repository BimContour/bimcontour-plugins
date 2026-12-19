using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Builds the temporary mass basis: a loadable conceptual-mass family whose free-form bodies are
///     copies of the source elements' solids. Revit creates a wall by face only from a massing face, so
///     every run borrows the source geometry as a mass and removes it afterwards.
/// </summary>
public sealed class MassBasisBuilder
{
    private readonly ILogger<MassBasisBuilder> _logger;

    /// <summary>Creates the builder.</summary>
    public MassBasisBuilder(ILogger<MassBasisBuilder> logger)
    {
        _logger = logger;
    }

    /// <summary>The folder the temporary family is written to; it is created on demand.</summary>
    public static string TempDirectory =>
        Path.Combine(Path.GetTempPath(), "BimContour.Revit.WallByFace");

    /// <summary>
    ///     Creates the mass family file with one free-form body per source solid and returns its path.
    /// </summary>
    /// <param name="application">The Revit application of the current document.</param>
    /// <param name="solids">The source solids, in world coordinates.</param>
    /// <exception cref="InvalidOperationException">No mass template or no solid could be used.</exception>
    public string Create(Application application, IReadOnlyList<Solid> solids)
    {
        if (application is null) throw new ArgumentNullException(nameof(application));
        if (solids is null) throw new ArgumentNullException(nameof(solids));
        if (solids.Count == 0) throw new InvalidOperationException("Нет геометрии для массы-основы.");

        var template = ResolveTemplate(application);
        Directory.CreateDirectory(TempDirectory);

        var path = Path.Combine(TempDirectory, WallByFaceConstants.MassBasisFileName);
        if (File.Exists(path)) File.Delete(path);

        var familyDocument = application.NewFamilyDocument(template);
        try
        {
            var created = 0;
            using (var transaction = WallByFaceTransaction.Start(familyDocument, "Элементы по граням: масса-основа"))
            {
                foreach (var solid in solids)
                {
                    try
                    {
                        FreeFormElement.Create(familyDocument, solid);
                        created++;
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException exception)
                    {
                        // A degenerate or self-intersecting body cannot become a form; the other
                        // elements of the run are still processed.
                        _logger.LogWarning(exception, "WallByFace: тело не удалось перенести в массу-основу.");
                    }
                }

                if (transaction.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException("Revit отменил создание массы-основы.");
            }

            if (created == 0) throw new InvalidOperationException("Ни одно тело не перенесено в массу-основу.");

            familyDocument.SaveAs(path);
        }
        finally
        {
            familyDocument.Close(false);
        }

        return path;
    }

    /// <summary>Deletes the temporary family file; a locked or missing file is ignored.</summary>
    public static void DeleteFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
            // The next run overwrites the file; a leftover in %TEMP% must not fail the build.
        }
    }

    /// <summary>
    ///     Finds a conceptual-mass family template under the installed family templates: the Russian
    ///     «формообразующий элемент» template or its English «Metric Mass» counterpart. A conceptual
    ///     mass template is required: Wall by Face accepts massing faces only.
    /// </summary>
    private static string ResolveTemplate(Application application)
    {
        var root = application.FamilyTemplatePath;
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            throw new InvalidOperationException("Не найдена папка шаблонов семейств Revit.");

        var candidates = Directory.EnumerateFiles(root, "*.rft", SearchOption.AllDirectories)
            .Where(file => IsMassTemplate(Path.GetFileNameWithoutExtension(file)))
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return candidates.FirstOrDefault()
               ?? throw new InvalidOperationException(
                   "Не найден шаблон концептуальной массы (формообразующий элемент).");
    }

    private static bool IsMassTemplate(string name) =>
        name.Contains("формообразующ", StringComparison.OrdinalIgnoreCase)
        || (name.Contains("mass", StringComparison.OrdinalIgnoreCase)
            && (name.Contains("metric", StringComparison.OrdinalIgnoreCase)
                || name.Contains("метрич", StringComparison.OrdinalIgnoreCase)));
}
