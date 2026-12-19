using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Extensions;
using RevitStorageType = Autodesk.Revit.DB.StorageType;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     Matches the semantic model's positions to the current Revit document and evaluates the
///     required parameters of every matched element.
/// </summary>
/// <remarks>
///     The rule is evaluated by reading element facts directly instead of building Revit filters:
///     the model mixes type parameters, instance parameters, names and categories, and the matrix
///     needs the element's category anyway. The model match walks the document once and only
///     evaluates the positions whose classifier value or category the element can belong to; a
///     single position is evaluated over the same element set for its own specification tab.
/// </remarks>
public sealed class SemanticModelMatcher
{
    private static readonly IReadOnlyDictionary<string, BuiltInParameter> BuiltInParameters =
        new Dictionary<string, BuiltInParameter>(StringComparer.OrdinalIgnoreCase)
        {
            ["Площадь"] = BuiltInParameter.HOST_AREA_COMPUTED,
            ["Объем"] = BuiltInParameter.HOST_VOLUME_COMPUTED,
            ["Длина"] = BuiltInParameter.CURVE_ELEM_LENGTH
        };

    private readonly CategoryResolver _categories;
    private readonly ILogger<SemanticModelMatcher> _logger;

    public SemanticModelMatcher(CategoryResolver categories, ILogger<SemanticModelMatcher> logger)
    {
        _categories = categories ?? throw new ArgumentNullException(nameof(categories));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Matches every enabled position of the model against the document and returns the element
    ///     counts per category for the article matrix.
    /// </summary>
    public ModelMatchResult MatchModel(
        Document document,
        ReportModel model,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (model is null) throw new ArgumentNullException(nameof(model));

        var started = Stopwatch.StartNew();
        var positions = model.EnabledPositions;
        var warnings = new List<string>(model.Warnings);
        var counts = new Dictionary<ReportPosition, Dictionary<string, int>>();
        foreach (var position in positions)
            counts[position] = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        var evaluable = PreparePositions(positions, warnings);
        var plan = BuildPlan(document, evaluable);
        var typeCache = new Dictionary<long, ElementType?>();
        var elements = document.CollectElements().WhereElementIsNotElementType().ToElements();
        var total = elements.Count;
        var processed = 0;

        if (total > 0) progress?.Invoke(new ProgressReport("Сопоставление статей с моделью…", 0, total));

        foreach (var element in elements)
        {
            processed++;
            var facts = new ElementFacts(document, element, typeCache);
            foreach (var position in CandidatePositions(facts, plan))
            {
                if (!TryMatch(position, facts, plan.Categories, out var warning))
                {
                    if (warning is not null) warnings.Add(warning);
                    continue;
                }

                var category = facts.CategoryName.Length == 0 ? "Без категории" : facts.CategoryName;
                var categoryCounts = counts[position];
                categoryCounts[category] = categoryCounts.TryGetValue(category, out var count) ? count + 1 : 1;
            }

            if (processed % 100 == 0 || processed == total)
                progress?.Invoke(new ProgressReport(
                    $"Сопоставление статей: {processed}/{total}", processed, total));
        }

        var categoryNames = counts.Values
            .SelectMany(categoryCounts => categoryCounts.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var result = new ModelMatchResult(
            positions
                .Select(position => new PositionMatchCount(position, counts[position], Array.Empty<string>()))
                .ToList(),
            categoryNames,
            warnings.Distinct(StringComparer.Ordinal).ToList());

        _logger.LogInformation(
            "CodeSchedules: сопоставление семантической модели завершено за {Elapsed} мс — позиций: {Positions}, статей с элементами: {Matched}, категорий: {Categories}.",
            started.ElapsedMilliseconds,
            positions.Count,
            result.MatchedPositions,
            categoryNames.Count);

        return result;
    }

    /// <summary>
    ///     Matches one position against the document and returns its detailed elements: the values
    ///     of the position's columns and the fill status of every element.
    /// </summary>
    public PositionEvaluation MatchPosition(Document document, ReportPosition position)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (position is null) throw new ArgumentNullException(nameof(position));

        var warnings = new List<string>();
        var evaluable = PreparePositions(new[] { position }, warnings);
        if (evaluable.Count == 0)
            return new PositionEvaluation(position, Array.Empty<EvaluatedElement>(),
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase), Array.Empty<long>(), warnings);

        var plan = BuildPlan(document, evaluable);
        var typeCache = new Dictionary<long, ElementType?>();
        var elements = document.CollectElements().WhereElementIsNotElementType().ToElements();
        var matched = new List<EvaluatedElement>();
        var categoryCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var candidateIds = new List<long>(elements.Count);

        foreach (var element in elements)
        {
            var facts = new ElementFacts(document, element, typeCache);
            candidateIds.Add(facts.Id);

            if (!TryMatch(position, facts, plan.Categories, out var warning))
            {
                if (warning is not null) warnings.Add(warning);
                continue;
            }

            matched.Add(BuildEvaluatedElement(position, facts));
            var category = facts.CategoryName.Length == 0 ? "Без категории" : facts.CategoryName;
            categoryCounts[category] = categoryCounts.TryGetValue(category, out var count) ? count + 1 : 1;
        }

        matched.Sort(CompareElements);
        return new PositionEvaluation(
            position,
            matched,
            categoryCounts,
            candidateIds,
            warnings.Distinct(StringComparer.Ordinal).ToList());
    }

    /// <summary>
    ///     Filters the positions to the ones whose rule can be evaluated, adding one warning for each
    ///     position that cannot. An empty rule must not match every element, so it stays out of the
    ///     matching plan.
    /// </summary>
    private static List<ReportPosition> PreparePositions(
        IReadOnlyList<ReportPosition> positions,
        ICollection<string> warnings)
    {
        var evaluable = new List<ReportPosition>(positions.Count);
        foreach (var position in positions)
        {
            if (position.Classification.IsEmptyRule)
            {
                warnings.Add($"Позиция {PositionLabel(position)}: пустое правило классификации — статья не сопоставлена.");
                continue;
            }

            var unsupported = position.Classification.AllConditions.FirstOrDefault(condition =>
                !condition.IsEvaluable
                || condition.Operator == ComparisonOperator.Unknown
                || condition.Field.Kind == FieldReferenceKind.Material);
            if (unsupported is not null)
            {
                warnings.Add(
                    $"Позиция {PositionLabel(position)}: условие «{unsupported.RawField}» не распознано — статья не сопоставлена.");
                continue;
            }

            evaluable.Add(position);
        }

        return evaluable;
    }

    private MatchPlan BuildPlan(Document document, IReadOnlyList<ReportPosition> positions)
    {
        var categoryNames = positions
            .SelectMany(position => position.Classification.Categories)
            .Concat(positions
                .SelectMany(position => position.Classification.AllConditions)
                .Where(condition => condition.Field.Kind == FieldReferenceKind.Category)
                .SelectMany(condition => CategoryNamesOf(condition.Value)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var plan = new MatchPlan(CategoryMatcher.Create(document, categoryNames, _categories));

        foreach (var position in positions)
        {
            if (position.Classification.Method == ClassificationMethod.ClassifierDescription)
            {
                var parameter = position.Classification.Field?.ParameterName
                    ?? position.Classification.Parameter;
                if (parameter is not null && position.Classification.Values.Count > 0)
                {
                    if (!plan.ClassifierPositions.TryGetValue(parameter, out var groups))
                    {
                        groups = new Dictionary<string, List<ReportPosition>>(StringComparer.OrdinalIgnoreCase);
                        plan.ClassifierPositions.Add(parameter, groups);
                    }

                    foreach (var value in position.Classification.Values)
                    {
                        var key = NormalizeClassifierValue(value);
                        if (!groups.TryGetValue(key, out var list))
                        {
                            list = new List<ReportPosition>();
                            groups.Add(key, list);
                        }

                        list.Add(position);
                    }

                    continue;
                }
            }

            if (position.Classification.Method == ClassificationMethod.Category
                && position.Classification.Categories.Count > 0)
            {
                var grouped = false;
                foreach (var categoryName in position.Classification.Categories)
                {
                    var ids = plan.Categories.IdsFor(categoryName);
                    foreach (var id in ids)
                    {
                        if (!plan.CategoryPositions.TryGetValue(id.ToLong(), out var list))
                        {
                            list = new List<ReportPosition>();
                            plan.CategoryPositions.Add(id.ToLong(), list);
                        }

                        list.Add(position);
                        grouped = true;
                    }
                }

                if (grouped) continue;
            }

            plan.FallbackPositions.Add(position);
        }

        return plan;
    }

    /// <summary>
    ///     The positions that can match this element: the classifier-value group, the category group
    ///     and the fallback rules. The groups are keyed by the element's type classifier value and
    ///     category so most positions are not re-evaluated for every element.
    /// </summary>
    private static IEnumerable<ReportPosition> CandidatePositions(ElementFacts facts, MatchPlan plan)
    {
        foreach (var (parameter, groups) in plan.ClassifierPositions)
        {
            var value = facts.Get(parameter, typeOnly: true).Text;
            if (string.IsNullOrWhiteSpace(value)) continue;

            if (groups.TryGetValue(NormalizeClassifierValue(value), out var positions))
            {
                foreach (var position in positions) yield return position;
            }
        }

        if (facts.CategoryId is not null
            && plan.CategoryPositions.TryGetValue(facts.CategoryId.ToLong(), out var categoryPositions))
        {
            foreach (var position in categoryPositions) yield return position;
        }

        foreach (var position in plan.FallbackPositions) yield return position;
    }

    private static bool TryMatch(
        ReportPosition position,
        ElementFacts facts,
        CategoryMatcher categories,
        out string? warning)
    {
        warning = null;
        var classification = position.Classification;

        if (classification.Method == ClassificationMethod.ClassifierDescription
            && classification.Values.Count > 0)
        {
            var field = classification.Field;
            if (field is null) return false;

            var classifier = field.Kind == FieldReferenceKind.TypeParameter
                ? facts.Get(field.ParameterName ?? string.Empty, typeOnly: true)
                : facts.GetAny(field.ParameterName ?? string.Empty);
            if (!classifier.Exists) return false;
            if (!classification.Values.Any(value => classifier.MatchesText(value))) return false;
        }

        if (classification.Method == ClassificationMethod.Category
            && classification.Categories.Count > 0
            && !categories.Matches(facts.CategoryId, facts.CategoryName, classification.Categories))
        {
            return false;
        }

        var result = classification.Conditions is not null && classification.Conditions.HasLeaves
            ? EvaluateNode(classification.Conditions, facts, categories)
            : EvaluateFlat(classification.Properties, facts, categories);

        if (result is null)
        {
            warning = $"Позиция {PositionLabel(position)}: условие не распознано — статья не сопоставлена.";
            return false;
        }

        return result.Value;
    }

    private static bool? EvaluateNode(ConditionNode node, ElementFacts facts, CategoryMatcher categories)
    {
        if (node.Kind == ConditionNodeKind.Leaf)
            return node.Condition is null ? null : EvaluateCondition(node.Condition, facts, categories);

        if (node.Children.Count == 0)
            return node.Kind == ConditionNodeKind.And;

        var sawUnknown = false;
        if (node.Kind == ConditionNodeKind.And)
        {
            foreach (var child in node.Children)
            {
                var value = EvaluateNode(child, facts, categories);
                if (value == false) return false;
                if (value is null) sawUnknown = true;
            }

            return sawUnknown ? null : true;
        }

        foreach (var child in node.Children)
        {
            var value = EvaluateNode(child, facts, categories);
            if (value == true) return true;
            if (value is null) sawUnknown = true;
        }

        return sawUnknown ? null : false;
    }

    private static bool? EvaluateFlat(
        IReadOnlyList<ClassificationCondition> conditions,
        ElementFacts facts,
        CategoryMatcher categories)
    {
        if (conditions.Count == 0) return null;

        foreach (var condition in conditions)
        {
            var value = EvaluateCondition(condition, facts, categories);
            if (value == false) return false;
            if (value is null) return null;
        }

        return true;
    }

    private static bool? EvaluateCondition(
        ClassificationCondition condition,
        ElementFacts facts,
        CategoryMatcher categories)
    {
        if (!condition.IsEvaluable || condition.Operator == ComparisonOperator.Unknown) return null;

        if (condition.Value.IsEmpty
            && condition.Field.Kind is FieldReferenceKind.Bounding or FieldReferenceKind.Material)
        {
            // An empty condition value is an export artefact, not a rule: it must not narrow (or
            // widen) the position. The validator reports it.
            return true;
        }

        switch (condition.Field.Kind)
        {
            case FieldReferenceKind.Category:
                return categories.Matches(
                    facts.CategoryId,
                    facts.CategoryName,
                    CategoryNamesOf(condition.Value));

            case FieldReferenceKind.ElementName:
                return CompareText(facts.Name, condition);

            case FieldReferenceKind.InstanceParameter:
            case FieldReferenceKind.TypeParameter:
                {
                    var value = facts.Get(
                        condition.Field.ParameterName ?? string.Empty,
                        condition.Field.Kind == FieldReferenceKind.TypeParameter);
                    return CompareParameter(value, condition);
                }

            case FieldReferenceKind.Bounding:
                return CompareBounding(facts, condition);

            default:
                return null;
        }
    }

    private static bool CompareParameter(ParameterSnapshot value, ClassificationCondition condition)
    {
        if (condition.Operator == ComparisonOperator.Exists) return value.Exists;
        if (!value.Exists)
        {
            return condition.Operator is ComparisonOperator.NotEquals or ComparisonOperator.NotIn
                or ComparisonOperator.NotContains;
        }

        switch (condition.Operator)
        {
            case ComparisonOperator.Equals:
                return ValueEquals(value, condition.Value);

            case ComparisonOperator.NotEquals:
                return !ValueEquals(value, condition.Value);

            case ComparisonOperator.In:
                return condition.Value.Items.Any(item => ValueEquals(value, item));

            case ComparisonOperator.NotIn:
                return !condition.Value.Items.Any(item => ValueEquals(value, item));

            case ComparisonOperator.Contains:
                return condition.Value.Text is not null && value.Contains(condition.Value.Text);

            case ComparisonOperator.NotContains:
                return condition.Value.Text is null || !value.Contains(condition.Value.Text);

            case ComparisonOperator.GreaterThan:
            case ComparisonOperator.GreaterOrEqual:
            case ComparisonOperator.LessThan:
            case ComparisonOperator.LessOrEqual:
                return CompareNumeric(value.NumericValue, condition);

            default:
                return false;
        }
    }

    private static bool CompareText(string text, ClassificationCondition condition)
    {
        switch (condition.Operator)
        {
            case ComparisonOperator.Equals:
                return TextEquals(text, condition.Value);

            case ComparisonOperator.NotEquals:
                return !TextEquals(text, condition.Value);

            case ComparisonOperator.In:
                return condition.Value.Items.Any(item => TextEquals(text, item));

            case ComparisonOperator.NotIn:
                return !condition.Value.Items.Any(item => TextEquals(text, item));

            case ComparisonOperator.Contains:
                return condition.Value.Text is not null
                       && text.Contains(condition.Value.Text, StringComparison.OrdinalIgnoreCase);

            case ComparisonOperator.NotContains:
                return condition.Value.Text is null
                       || !text.Contains(condition.Value.Text, StringComparison.OrdinalIgnoreCase);

            case ComparisonOperator.Exists:
                return text.Length > 0;

            default:
                return false;
        }
    }

    private static bool ValueEquals(ParameterSnapshot value, ConditionValue expected)
    {
        if (expected.Kind == ConditionValueKind.Array)
            return expected.Items.Any(item => ValueEquals(value, item));

        if (expected.Kind == ConditionValueKind.Number)
            return value.NumericValue is { } actual && NumbersEqual(actual, expected.Number);

        if (expected.Kind == ConditionValueKind.Boolean)
        {
            var expectedBool = expected.Boolean == true;
            if (value.Integer is { } integer) return (integer != 0) == expectedBool;
            if (value.Number is { } number) return (Math.Abs(number) > 1e-9) == expectedBool; return bool.TryParse(value.Text, out var parsed) && parsed == expectedBool;
        }

        if (expected.Kind == ConditionValueKind.Null)
            return !value.IsFilled;

        var text = expected.Text;
        if (string.IsNullOrWhiteSpace(text)) return !value.IsFilled;

        return value.MatchesText(text!);
    }

    private static bool TextEquals(string actual, ConditionValue expected)
    {
        if (expected.Kind == ConditionValueKind.Array)
            return expected.Items.Any(item => TextEquals(actual, item));

        if (expected.Kind == ConditionValueKind.Null)
            return string.IsNullOrWhiteSpace(actual);

        if (expected.Kind == ConditionValueKind.Number)
        {
            return double.TryParse(actual.Trim().Replace(',', '.'), NumberStyles.Float,
                       CultureInfo.InvariantCulture, out var number)
                   && NumbersEqual(number, expected.Number);
        }

        return string.Equals(actual.Trim(), (expected.Text ?? string.Empty).Trim(),
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool CompareNumeric(double? actual, ClassificationCondition condition)
    {
        if (actual is null) return false;

        var expected = condition.Value.Number
                       ?? (double.TryParse((condition.Value.Text ?? string.Empty).Trim().Replace(',', '.'),
                           NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                           ? number
                           : null);
        if (expected is null) return false;

        return condition.Operator switch
        {
            ComparisonOperator.GreaterThan => actual.Value > expected.Value + 1e-9,
            ComparisonOperator.GreaterOrEqual => actual.Value >= expected.Value - 1e-9,
            ComparisonOperator.LessThan => actual.Value < expected.Value - 1e-9,
            ComparisonOperator.LessOrEqual => actual.Value <= expected.Value + 1e-9,
            _ => false
        };
    }

    private static bool CompareBounding(ElementFacts facts, ClassificationCondition condition)
    {
        var coordinate = facts.BoundingCoordinate(condition.Field.ParameterName);
        if (coordinate is null) return false;

        if (condition.Value.Number is null && string.IsNullOrWhiteSpace(condition.Value.Text)) return true;

        return CompareNumeric(coordinate, condition);
    }

    private static bool NumbersEqual(double? actual, double? expected)
    {
        if (actual is null || expected is null) return false;
        return Math.Abs(actual.Value - expected.Value) <= 1e-6;
    }

    private static EvaluatedElement BuildEvaluatedElement(ReportPosition position, ElementFacts facts)
    {
        var columns = position.Parameters.EffectiveColumns;
        var values = new List<EvaluatedElementParameter>(columns.Count);
        foreach (var column in columns)
        {
            var snapshot = facts.GetAny(column);
            values.Add(new EvaluatedElementParameter(column, snapshot.Display, snapshot.IsFilled, snapshot.Exists));
        }

        var required = position.Parameters.Required;
        var missing = new List<string>();
        var filled = 0;
        foreach (var parameter in required)
        {
            var snapshot = facts.GetAny(parameter);
            if (snapshot.IsFilled) filled++;
            else missing.Add(parameter);
        }

        var status = required.Count == 0
            ? ElementFillStatus.NoRequirements
            : filled == 0
                ? ElementFillStatus.Empty
                : filled == required.Count
                    ? ElementFillStatus.Complete
                    : ElementFillStatus.Partial;

        return new EvaluatedElement(
            facts.Id,
            facts.UniqueId,
            facts.CategoryName,
            facts.FamilyName,
            facts.TypeName,
            facts.Name,
            values,
            status,
            filled,
            required.Count,
            missing);
    }

    private static int CompareElements(EvaluatedElement left, EvaluatedElement right)
    {
        var result = string.Compare(left.Category, right.Category, StringComparison.OrdinalIgnoreCase);
        if (result != 0) return result;

        result = string.Compare(left.FamilyAndType, right.FamilyAndType, StringComparison.OrdinalIgnoreCase);
        if (result != 0) return result;

        return left.ElementId.CompareTo(right.ElementId);
    }

    private static IEnumerable<string> CategoryNamesOf(ConditionValue value)
    {
        switch (value.Kind)
        {
            case ConditionValueKind.String:
                if (!string.IsNullOrWhiteSpace(value.Text)) yield return value.Text!.Trim();
                break;

            case ConditionValueKind.Array:
                foreach (var item in value.Items)
                {
                    if (item.Kind == ConditionValueKind.String && !string.IsNullOrWhiteSpace(item.Text))
                        yield return item.Text!.Trim();
                }

                break;
        }
    }

    private static string NormalizeClassifierValue(string value) => value.Trim();

    private static string PositionLabel(ReportPosition position) =>
        position.Code.Length > 0 ? position.Code : "«" + position.Article + "»";

    /// <summary>The matching plan of one model or position.</summary>
    private sealed class MatchPlan
    {
        public MatchPlan(CategoryMatcher categories)
        {
            Categories = categories;
        }

        /// <summary>Positions grouped by classifier parameter and its normalized values.</summary>
        public Dictionary<string, Dictionary<string, List<ReportPosition>>> ClassifierPositions { get; } =
            new(StringComparer.Ordinal);

        /// <summary>Category positions grouped by the category id.</summary>
        public Dictionary<long, List<ReportPosition>> CategoryPositions { get; } = new();

        /// <summary>Positions that are tested against every element.</summary>
        public List<ReportPosition> FallbackPositions { get; } = new();

        /// <summary>The resolved category names of the plan.</summary>
        public CategoryMatcher Categories { get; }
    }

    /// <summary>
    ///     Resolves the model's category names once and answers whether an element's category is one
    ///     of them. A name that does not resolve to a document category is compared with the
    ///     element's localized category name, so a report exported in one language still has a
    ///     chance to match the session language.
    /// </summary>
    private sealed class CategoryMatcher
    {
        private readonly Dictionary<string, HashSet<long>> _idsByName;
        private readonly HashSet<string> _unresolvedNames;

        private CategoryMatcher(
            Dictionary<string, HashSet<long>> idsByName,
            HashSet<string> unresolvedNames)
        {
            _idsByName = idsByName;
            _unresolvedNames = unresolvedNames;
        }

        public static CategoryMatcher Create(
            Document document,
            IReadOnlyList<string> names,
            CategoryResolver resolver)
        {
            var idsByName = new Dictionary<string, HashSet<long>>(StringComparer.OrdinalIgnoreCase);
            var unresolved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (names.Count == 0) return new CategoryMatcher(idsByName, unresolved);

            var resolution = resolver.Resolve(document, names);
            foreach (var name in names)
            {
                var ids = resolution.IdsFor(name);
                if (ids.Count == 0)
                {
                    unresolved.Add(name);
                    continue;
                }

                idsByName[name] = ids.Select(id => id.ToLong()).ToHashSet();
            }

            return new CategoryMatcher(idsByName, unresolved);
        }

        public IReadOnlyList<ElementId> IdsFor(string name) =>
            _idsByName.TryGetValue(name, out var ids)
                ? ids.Select(id => ElementIdCompat.From(id)).ToList()
                : Array.Empty<ElementId>();

        public bool Matches(ElementId? categoryId, string categoryName, IEnumerable<string> names)
        {
            foreach (var name in names)
            {
                if (Matches(categoryId, categoryName, name)) return true;
            }

            return false;
        }

        public bool Matches(ElementId? categoryId, string categoryName, string name)
        {
            if (_idsByName.TryGetValue(name, out var ids))
                return categoryId is not null && ids.Contains(categoryId.ToLong());

            return _unresolvedNames.Contains(name)
                   && string.Equals(categoryName, name, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    ///     The element facts used by the rule evaluation: category, name, type and cached parameter
    ///     values. Caching matters because several positions share the same parameters.
    /// </summary>
    private sealed class ElementFacts
    {
        private readonly Element _element;
        private readonly ElementType? _type;
        private readonly Dictionary<string, ParameterSnapshot> _parameters = new(StringComparer.Ordinal);

        public ElementFacts(Document document, Element element, IDictionary<long, ElementType?> typeCache)
        {
            _element = element;
            Id = element.Id.ToLong();
            UniqueId = element.UniqueId;
            CategoryName = SafeCategoryName(element);
            CategoryId = SafeCategoryId(element);
            Name = SafeName(element);
            _type = ResolveType(document, element, typeCache);

            if (element is FamilyInstance instance)
            {
                FamilyName = SafeName(instance.Symbol?.Family);
                TypeName = SafeName(instance.Symbol);
            }
            else
            {
                TypeName = SafeName(_type);
            }
        }

        public long Id { get; }

        public string UniqueId { get; }

        public string CategoryName { get; }

        public ElementId? CategoryId { get; }

        public string Name { get; }

        public string FamilyName { get; } = string.Empty;

        public string TypeName { get; } = string.Empty;

        public ParameterSnapshot Get(string name, bool typeOnly)
        {
            var key = (typeOnly ? "T|" : "I|") + name;
            if (_parameters.TryGetValue(key, out var cached)) return cached;

            Parameter? parameter = null;
            if (typeOnly)
            {
                parameter = _type?.LookupParameter(name);
            }
            else
            {
                parameter = _element.LookupParameter(name);
            }

            if (parameter is null && BuiltInParameters.TryGetValue(name, out var builtIn))
            {
                parameter = typeOnly
                    ? _type?.get_Parameter(builtIn)
                    : _element.get_Parameter(builtIn);
            }

            var snapshot = ParameterSnapshot.From(parameter);
            _parameters[key] = snapshot;
            return snapshot;
        }

        public ParameterSnapshot GetAny(string name)
        {
            var instance = Get(name, typeOnly: false);
            if (instance.IsFilled) return instance;

            var type = Get(name, typeOnly: true);
            return type.Exists ? type : instance;
        }

        public double? BoundingCoordinate(string? side)
        {
            try
            {
                var box = _element.get_BoundingBox(null);
                if (box is null) return null;

                var value = side switch
                {
                    "Bottom" => box.Min.Z,
                    "Top" => box.Max.Z,
                    "Left" => box.Min.X,
                    "Right" => box.Max.X,
                    _ => (double?)null
                };

                // Revit internal units are feet; the Tangl report exports the model coordinates in
                // millimetres (the formulas multiply by millimetre parameters).
                return value * 304.8d;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static ElementType? ResolveType(
            Document document,
            Element element,
            IDictionary<long, ElementType?> cache)
        {
            var typeId = element.GetTypeId();
            if (typeId is null || typeId == ElementId.InvalidElementId) return null;

            var key = typeId.ToLong();
            if (cache.TryGetValue(key, out var cached)) return cached;

            ElementType? type = null;
            try
            {
                type = document.GetElement(typeId) as ElementType;
            }
            catch (Exception)
            {
                // A stale or negative type id cannot be resolved; the element simply has no type.
            }

            cache[key] = type;
            return type;
        }

        private static string SafeCategoryName(Element element)
        {
            try
            {
                return element.Category?.Name ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static ElementId? SafeCategoryId(Element element)
        {
            try
            {
                return element.Category?.Id;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string SafeName(Element? element)
        {
            try
            {
                return element?.Name ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }
    }

    /// <summary>
    ///     A parameter value read for the rule evaluation and the specification table. The display
    ///     value prefers Revit's formatted value (with units), while the comparisons use the raw
    ///     storage value.
    /// </summary>
    private sealed class ParameterSnapshot
    {
        private ParameterSnapshot(
            bool exists,
            RevitStorageType? storageType,
            string text,
            long? integer,
            double? number,
            string display)
        {
            Exists = exists;
            StorageType = storageType;
            Text = text;
            Integer = integer;
            Number = number;
            Display = display;
        }

        public bool Exists { get; }

        public RevitStorageType? StorageType { get; }

        public string Text { get; }

        public long? Integer { get; }

        public double? Number { get; }

        public string Display { get; }

        public bool IsFilled
        {
            get
            {
                if (!Exists || StorageType is not { } storageType) return false;

                return storageType switch
                {
                    RevitStorageType.String => !string.IsNullOrWhiteSpace(Text),
                    RevitStorageType.Integer => true,
                    RevitStorageType.Double => Number is { } number && !double.IsNaN(number),
                    RevitStorageType.ElementId => Integer is { } id && id != ElementId.InvalidElementId.ToLong(),
                    _ => false
                };
            }
        }

        public double? NumericValue
        {
            get
            {
                if (Integer is { } integer) return integer;
                if (Number is { } number) return number;

                // Project parameters that hold 0/1 are often text; the report compares them to the
                // number 1, so a numeric text value must compare numerically too.
                return double.TryParse(
                    Text.Trim().Replace(',', '.'),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var parsed)
                    ? parsed
                    : null;
            }
        }

        public bool Contains(string value) =>
            Text.Contains(value, StringComparison.OrdinalIgnoreCase)
            || Display.Contains(value, StringComparison.OrdinalIgnoreCase);

        public bool MatchesText(string expected)
        {
            var target = expected.Trim();
            if (string.Equals(Text.Trim(), target, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(Display.Trim(), target, StringComparison.OrdinalIgnoreCase)) return true;

            if (Integer is { } integer && string.Equals(
                    integer.ToString(CultureInfo.InvariantCulture), target, StringComparison.Ordinal))
            {
                return true;
            }

            return Number is { } number
                   && string.Equals(
                       number.ToString("0.################", CultureInfo.InvariantCulture), target,
                       StringComparison.Ordinal);
        }

        public static ParameterSnapshot From(Parameter? parameter)
        {
            if (parameter is null)
                return new ParameterSnapshot(false, null, string.Empty, null, null, string.Empty);

            try
            {
                var storageType = parameter.StorageType;
                var text = storageType == RevitStorageType.String ? parameter.AsString() ?? string.Empty : string.Empty;
                long? integer = storageType switch
                {
                    RevitStorageType.Integer => parameter.AsInteger(),
                    RevitStorageType.ElementId => parameter.AsElementId()?.ToLong(),
                    _ => null
                };
                double? number = storageType == RevitStorageType.Double ? parameter.AsDouble() : null;
                var display = DisplayOf(parameter, storageType, text, integer);
                return new ParameterSnapshot(true, storageType, text, integer, number, display);
            }
            catch (Exception)
            {
                return new ParameterSnapshot(true, null, string.Empty, null, null, string.Empty);
            }
        }

        private static string DisplayOf(
            Parameter parameter,
            RevitStorageType storageType,
            string text,
            long? integer)
        {
            switch (storageType)
            {
                case RevitStorageType.String:
                    return text;

                case RevitStorageType.Integer:
                    return integer?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

                case RevitStorageType.Double:
                    {
                        var formatted = parameter.AsValueString();
                        return string.IsNullOrWhiteSpace(formatted)
                            ? (parameter.AsDouble()).ToString("0.################", CultureInfo.InvariantCulture)
                            : formatted;
                    }

                case RevitStorageType.ElementId:
                    return integer?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

                default:
                    return string.Empty;
            }
        }
    }
}
