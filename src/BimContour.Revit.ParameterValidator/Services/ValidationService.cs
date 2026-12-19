using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterValidator.Core.Classification;
using BimContour.Revit.ParameterValidator.Core.Models;
using BimContour.Revit.ParameterValidator.Core.Validation;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.ParameterValidator.Services;

/// <summary>
///     Reads the classifier table and validates the document's model elements against it. Read-only: no
///     transaction is opened and the model is never written. Runs on the Revit thread.
///     The per-element half lives in <c>ValidationService.Elements.cs</c>.
/// </summary>
public sealed partial class ValidationService
{
    /// <summary>The model elements are checked in batches, so the progress bar moves smoothly.</summary>
    private const int ProgressStep = 1000;

    private readonly ILogger<ValidationService> _logger;
    private readonly CategoryResolver _categoryResolver = new();
    private readonly ClassifierTableReader _tableReader = new();

    public ValidationService(ILogger<ValidationService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Reads the classifier table workbook. Exceptions are not swallowed: the caller reports the failure
    ///     to the user.
    /// </summary>
    /// <param name="filePath">The path to the .xlsx workbook.</param>
    /// <returns>The parsed table.</returns>
    public ClassifierTable LoadTable(string filePath) => _tableReader.Read(filePath);

    /// <summary>
    ///     Validates the document against the classifier table of the settings.
    /// </summary>
    /// <param name="document">The document to read; the caller guarantees the Revit thread.</param>
    /// <param name="settings">
    ///     The table path, the code parameter name, the excluded categories and the detail components
    ///     flag.
    /// </param>
    /// <param name="progress">Optional phase and item progress; reported in batches.</param>
    /// <returns>The records, the aggregate, the warnings and the exclusion count.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null" />.</exception>
    public ValidationRunResult Analyze(
        Document document,
        ValidationSettings settings,
        IProgress<(int Done, int Total, string Phase)>? progress)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var warnings = new List<string>();

        progress?.Report((0, 0, "Чтение таблицы"));
        var table = LoadTable(settings.TableFilePath);
        warnings.AddRange(table.Warnings);
        var rules = ValidationRuleSetBuilder.Build(table, CodeListParser.Parse(settings.PlaceholderCodes));

        var aliasMap = ResolveCategories(document, table, warnings);

        progress?.Report((0, 0, "Сбор элементов"));
        var (candidates, excludedCount) = CollectCandidates(document, settings);

        var elements = ReadElements(
            document, candidates, settings, rules, aliasMap, progress);
        var report = ValidationEngine.Analyze(elements, rules);

        progress?.Report((report.Records.Count, report.Records.Count, "Готово"));

        var result = new ValidationRunResult(
            report.Records,
            report.Summary,
            warnings,
            excludedCount,
            settings.TableFilePath);
        LogSummary(result);
        return result;
    }

    private void LogSummary(ValidationRunResult result)
    {
        var summary = result.Summary;
        _logger.LogInformation(
            "ParameterValidator: проверено {Total} элементов по таблице «{Table}» — в порядке: {Ok}, не участвует: {NotParticipating}, код не заполнен: {MissingCode}, неверный код: {InvalidCode}, не заполнено: {MissingRequired}, неверное значение: {InvalidValue}; пропущено: {Excluded}.",
            summary.Total,
            result.TablePath,
            summary.OkCount,
            summary.NotParticipatingCount,
            summary.MissingCodeCount,
            summary.InvalidCodeCount,
            summary.MissingRequiredCount,
            summary.InvalidValueCount,
            result.ExcludedCount);
    }

    /// <summary>
    ///     Resolves the distinct classifier table category names against the document and maps the found ids
    ///     back to the aliases. Names that match no model category become warnings: their rules are
    ///     not applied to any element.
    /// </summary>
    private CategoryAliasMap ResolveCategories(Document document, ClassifierTable table, List<string> warnings)
    {
        var categoryNames = table.Rows
            .Select(row => row.CategoryName)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var resolution = _categoryResolver.Resolve(document, categoryNames);
        foreach (var name in resolution.UnresolvedNames)
            warnings.Add($"Категория «{name}» не найдена в модели — правила таблицы по ней не применяются.");

        foreach (var pair in resolution.FallbackIdsByName)
            warnings.Add(resolution.FallbackNote(document, new[] { pair.Key }, pair.Value));

        return new CategoryAliasMap(resolution);
    }

    /// <summary>
    ///     Collects every instance of the model categories and, when the settings ask for them, the
    ///     detail components («Элементы узлов», an annotation category), skipping the built-in noise
    ///     categories always and the categories excluded in the settings (the latter are counted).
    ///     The element's level association does not restrict the set — a model element is validated
    ///     wherever it sits. Elements without a category are kept: the engine reports them as not
    ///     participating.
    /// </summary>
    private static (List<Element> Candidates, int ExcludedCount) CollectCandidates(
        Document document,
        ValidationSettings settings)
    {
        var categoryIds = document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .ToList();

        // Detail components are annotation elements, so they stay out of the model categories unless
        // the document settings opt in.
        if (settings.ValidateDetailComponents)
        {
            var detailComponents = BuiltInCategory.OST_DetailComponents.ToCategory(document);
            if (detailComponents is not null && !categoryIds.Contains(detailComponents.Id))
                categoryIds.Add(detailComponents.Id);
        }

        if (categoryIds.Count == 0) return (new List<Element>(), 0);

        var noiseIds = NoiseCategories.Ids(document);
        var excludedIds = new HashSet<long>(settings.ExcludedCategoryIds);

        var candidates = new List<Element>();
        var excludedCount = 0;
        foreach (var element in document.CollectElements()
                     .WherePasses(new ElementMulticategoryFilter(categoryIds))
                     .Instances()
                     .ToElements())
        {
            if (element.Category is not null)
            {
                var categoryId = element.Category.Id;
                if (noiseIds.Contains(categoryId)) continue;

                if (excludedIds.Contains(ToElementIdValue(categoryId)))
                {
                    excludedCount++;
                    continue;
                }
            }

            candidates.Add(element);
        }

        return (candidates, excludedCount);
    }

#if REVIT2024_OR_GREATER
    /// <summary>
    ///     The 64-bit element id value. Revit 2022/2023 expose only the 32-bit integer value; such
    ///     ids above <see cref="int.MaxValue" /> read as negative and must not be resolved by id.
    /// </summary>
    private static long ToElementIdValue(ElementId elementId) => elementId.Value;
#else
    /// <summary>
    ///     The 64-bit element id value. Revit 2022/2023 expose only the 32-bit integer value; such
    ///     ids above <see cref="int.MaxValue" /> read as negative and must not be resolved by id.
    /// </summary>
    private static long ToElementIdValue(ElementId elementId) => elementId.IntegerValue;
#endif
}
