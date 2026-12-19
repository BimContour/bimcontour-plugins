using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Marks the element types of the categories excluded from the AI with the stub code («999»).
///     The excluded categories are collected separately from the AI snapshot, so their elements never
///     reach the «Выбор» table or the model; all their types receive the stub in a single
///     <see cref="CodeWriter" /> transaction right on collection. The stub overwrites the type's
///     current code and never creates type duplicates.
/// </summary>
public sealed class ExcludedCategoryService
{
    private readonly CodeWriter _writer;
    private readonly ILogger<ExcludedCategoryService> _logger;

    public ExcludedCategoryService(CodeWriter writer, ILogger<ExcludedCategoryService> logger)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Collects the excluded categories' instances and writes the stub code into their types. The
    ///     caller guarantees the Revit thread; the write is one transaction. A type that cannot be
    ///     written is counted and logged, never thrown.
    /// </summary>
    public ExcludedCategoryOutcome Apply(
        Document document,
        IReadOnlyList<string> excludedCategories,
        string parameterName)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var categoryIds = ExcludedCategoryNames.ResolveCategoryIds(document, excludedCategories);
        if (categoryIds.Count == 0) return ExcludedCategoryOutcome.Empty;

        var elements = document.CollectElements()
            .WherePasses(new ElementMulticategoryFilter(categoryIds))
            .Instances()
            .ToElements()
            .ToList();
        if (elements.Count == 0) return ExcludedCategoryOutcome.Empty;

        var (targets, withoutType, withoutParameter) = BuildTargets(document, elements, parameterName);
        if (targets.Count == 0)
            return new ExcludedCategoryOutcome(
                elements.Count, 0, 0, withoutType, withoutParameter, 0, 0);

        var plan = StubCodePlanner.Build(targets);

        // No type needs the stub: every excluded type already carries it.
        var applied = plan.TypeWrites.Count == 0 ? null : _writer.Apply(document, plan, parameterName);

        var outcome = Count(plan, applied, elements.Count, withoutType, withoutParameter);
        Log(outcome);
        return outcome;
    }

    /// <summary>
    ///     Projects the collected instances into stub targets, reading each type's current code once.
    ///     An instance whose type cannot be resolved (a sheet) or whose type has no writable code
    ///     parameter cannot be stamped and is counted instead of failing the write pass.
    /// </summary>
    private (List<StubCodeTarget> Targets, int WithoutType, int WithoutParameter) BuildTargets(
        Document document,
        IReadOnlyList<Element> elements,
        string parameterName)
    {
        var targets = new List<StubCodeTarget>(elements.Count);
        var types = new Dictionary<long, TypeTarget?>();
        var withoutType = 0;
        var withoutParameter = 0;

        foreach (var element in elements)
        {
            try
            {
                var typeElementId = element.GetTypeId();
                if (typeElementId == ElementId.InvalidElementId)
                {
                    withoutType++;
                    continue;
                }

                var key = typeElementId.ToLong();
                if (!types.TryGetValue(key, out var info))
                {
                    var typeElement = typeElementId.ToElementOrDefault<ElementType>(document);
                    info = typeElement is null ? null : ReadTypeTarget(typeElement, parameterName);
                    types[key] = info;
                }

                if (info is null)
                {
                    withoutType++;
                    continue;
                }

                if (!info.Writable)
                {
                    withoutParameter++;
                    continue;
                }

                targets.Add(new StubCodeTarget(element.Id.ToLong(), info.UniqueId, key, info.CurrentCode));
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "AssignerClass: не удалось прочитать тип элемента {ElementId} категории-исключения.",
                    element.Id.ToLong());
                withoutType++;
            }
        }

        return (targets, withoutType, withoutParameter);
    }

    /// <summary>
    ///     Reads the type's identity and current code, and checks the code parameter once per type:
    ///     a type without a writable string parameter cannot be marked and is counted, not written.
    /// </summary>
    private static TypeTarget ReadTypeTarget(ElementType type, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) return new TypeTarget(type.UniqueId, null, false);

        try
        {
            var parameter = type.FindParameter(parameterName);
            if (parameter is null || parameter.IsReadOnly || parameter.StorageType != StorageType.String)
                return new TypeTarget(type.UniqueId, null, false);

            var value = parameter.AsString()?.Trim();
            return new TypeTarget(
                type.UniqueId, string.IsNullOrEmpty(value) ? null : value, writable: true);
        }
        catch (Exception)
        {
            return new TypeTarget(type.UniqueId, null, false);
        }
    }

    /// <summary>
    ///     Counts the pass from the actual per-row statuses: a planned type write can turn into a
    ///     failure on the Revit side.
    /// </summary>
    private static ExcludedCategoryOutcome Count(
        WritePlan plan,
        ApplyResult? applied,
        int excludedElements,
        int withoutType,
        int withoutParameter)
    {
        IReadOnlyList<(long ElementId, WriteStatus Status, string? Reason)> rows;
        if (applied is not null)
        {
            rows = applied.RowOutcomes;
        }
        else
        {
            rows = plan.Rows
                .Select(row => (row.ElementId, row.Status, (string?)null))
                .ToList();
        }

        var marked = rows.Count(row => row.Status == WriteStatus.WrittenToType);
        var already = rows.Count(row => row.Status == WriteStatus.Unchanged);
        var failed = rows.Count(row => row.Status == WriteStatus.Failed);
        var noType = withoutType + rows.Count(row => row.Status == WriteStatus.NoAssignment);

        return new ExcludedCategoryOutcome(
            excludedElements, marked, already, noType, withoutParameter, failed,
            applied?.TypesWritten ?? 0);
    }

    private void Log(ExcludedCategoryOutcome outcome)
    {
        if (outcome.FailedElements > 0)
        {
            _logger.LogWarning(
                "AssignerClass: код {Code} не записан {Failed} элементам категорий-исключений (типов записано {Types}).",
                StubCodePlanner.DefaultCode,
                outcome.FailedElements,
                outcome.TypesWritten);
            return;
        }

        _logger.LogInformation(
            "AssignerClass: категории-исключения — найдено {Elements}, код {Code} записан {Marked} элементам ({Types} типов), уже был у {Already}, без типа {WithoutType}, без параметра {WithoutParameter}.",
            outcome.ExcludedElements,
            StubCodePlanner.DefaultCode,
            outcome.MarkedElements,
            outcome.TypesWritten,
            outcome.AlreadyMarked,
            outcome.WithoutType,
            outcome.WithoutParameter);
    }

    /// <summary>One distinct type of an excluded category: its identity, current code and whether the stub can be written.</summary>
    private sealed class TypeTarget
    {
        public TypeTarget(string uniqueId, string? currentCode, bool writable)
        {
            UniqueId = uniqueId;
            CurrentCode = currentCode;
            Writable = writable;
        }

        public string UniqueId { get; }

        public string? CurrentCode { get; }

        public bool Writable { get; }
    }
}
