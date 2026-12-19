using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Builds the rules file from the document's current codes: every element type whose code
///     parameter is filled becomes evidence for the rules the AI applies to other files of the same
///     object. The snapshot reader supplies the same descriptors the assignment prompt sends, so the
///     generated rules and the prompt describe a type by the same fields.
/// </summary>
public sealed class ModelContextService
{
    /// <summary>
    ///     The type parameter that names the code in the model: Revit fills it from the connected
    ///     classification table, so it is available without the working set of positions.
    /// </summary>
    private const string CodeDescriptionParameterName = "Описание по классификатору";

    private readonly ElementSnapshotService _snapshot;
    private readonly WorkingSetService _workingSet;
    private readonly ILogger<ModelContextService> _logger;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ModelContextService" /> class.
    /// </summary>
    /// <param name="snapshot">The snapshot reader that collects the document's element types.</param>
    /// <param name="workingSet">The working set whose position titles name the code sections.</param>
    /// <param name="logger">The logger that records how many types carry a code.</param>
    public ModelContextService(
        ElementSnapshotService snapshot,
        WorkingSetService workingSet,
        ILogger<ModelContextService> logger)
    {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _workingSet = workingSet ?? throw new ArgumentNullException(nameof(workingSet));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Builds the markdown instruction from the collected types that carry a code.
    /// </summary>
    /// <param name="document">The document to read; the caller guarantees the Revit thread.</param>
    /// <param name="parameterName">The type parameter whose filled code marks an example.</param>
    /// <param name="excludedCategories">
    ///     The <c>BuiltInCategory</c> names left out of the AI classification; their elements are not
    ///     examples either.
    /// </param>
    /// <param name="builtAt">The generation time written into the file header.</param>
    /// <returns>
    ///     The generated file, or <see langword="null" /> when no collected type has a filled code.
    /// </returns>
    /// <remarks>The file limits and the truncation note are applied by the Core generator.</remarks>
    public ModelContextFile? Build(
        Document document,
        string parameterName,
        IReadOnlyList<string>? excludedCategories,
        DateTime builtAt)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var samples = _snapshot.Build(document, parameterName, excludedCategories).Types
            .Where(type => !string.IsNullOrWhiteSpace(type.Descriptor.CurrentTypeCode))
            .Select(type => new ModelContextSample(
                type.Descriptor, type.InstanceCount, ReadCodeDescription(document, type.Descriptor)))
            .ToList();

        _logger.LogInformation(
            "AssignerClass: параметризация модели — типов с заполненным кодом {TypeCount}.",
            samples.Count);

        return ModelContextBuilder.Build(samples, _workingSet.Positions, document.Title, builtAt);
    }

    /// <summary>
    ///     Reads the code description the model itself carries: the type's «Описание по классификатору»
    ///     parameter is computed by the connected classification table, so it names the code even when
    ///     the working set has no position for it. The read is best-effort: an unreadable parameter
    ///     leaves the description empty.
    /// </summary>
    private static string? ReadCodeDescription(Document document, ElementDescriptor descriptor)
    {
        try
        {
            if (descriptor.TypeElementId <= 0) return null;

            var typeElement = descriptor.TypeElementId.ToElementId().ToElementOrDefault<ElementType>(document);
            var parameter = typeElement?.LookupParameter(CodeDescriptionParameterName);
            return parameter?.AsString();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
