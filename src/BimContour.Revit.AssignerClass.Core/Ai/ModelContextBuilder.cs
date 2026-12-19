using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Library;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Builds the model context file: a markdown instruction that turns the document's current
///     parameterization into rules for assigning codes to other files of the same object. The rules are
///     synthesized from the types that already carry a code — their categories, families, type-name
///     patterns, unique keywords, materials and thickness — and the concrete types that produced each
///     rule follow as a reference. The text is fenced into the prompt as data by
///     <see cref="PromptBuilder" />, exactly like any other project context file.
/// </summary>
public static class ModelContextBuilder
{
    private const string OutputDateFormat = "dd.MM.yyyy HH:mm";
    private const string EmptyCell = "—";
    private const string TruncationPrefix = "[файл сокращён:";
    private const string RulesHeader = "## Правила по кодам";
    private const string ExamplesHeader = "## Примеры по кодам (справочно)";

    private const int MaxExampleMaterialNames = 12;
    private const int MaxRuleMaterialNames = 8;
    private const int MaxRuleFamilyNames = 5;
    private const int MaxRuleKeywords = 6;
    private const int MaxRuleConfusions = 2;
    private const int MaxHintValues = 3;
    private const int MaxDimensionValues = 4;
    private const int MaxTitleLength = 80;
    private const int MinPatternPrefixLength = 4;
    private const int MaxFallbackTypeNames = 5;
    private const int MaxPatternTokens = 2;
    private const int MinKeywordLength = 4;
    private const double MaxThicknessMillimeters = 300;

    private static readonly char[] PatternSeparators = ['_', ' ', '-', '(', ')'];

    private static readonly string[] ServicePatternTokens = ["ud", "вн", "нр"];

    private static readonly Regex ThicknessMillimetersRegex = new(
        @"толщина\s+([0-9]+(?:[.,][0-9]+)?)\s*мм",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    ///     Builds the rules file from the collected samples, or returns <see langword="null" /> when no
    ///     sample carries a code: a document without parameterization has nothing to derive rules from.
    /// </summary>
    /// <param name="samples">The model's element types that already have a code.</param>
    /// <param name="positions">
    ///     The working-set positions: their titles name the code rules. A code without a position takes
    ///     the first non-empty description the model carries, or stays unnamed; the file never invents
    ///     a name.
    /// </param>
    /// <param name="documentTitle">The document name for the header and the file name, or <see langword="null" />.</param>
    /// <param name="builtAt">The generation time written into the header.</param>
    /// <param name="options">The limits; the defaults apply when omitted.</param>
    /// <returns>The generated file, or <see langword="null" /> when no sample carries a code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="samples" /> is <see langword="null" />.</exception>
    public static ModelContextFile? Build(
        IEnumerable<ModelContextSample>? samples,
        IReadOnlyList<ClassifierPosition>? positions,
        string? documentTitle,
        DateTime builtAt,
        ModelContextOptions? options = null)
    {
        if (samples is null) throw new ArgumentNullException(nameof(samples));

        options ??= new ModelContextOptions();

        var groups = GroupByCode(samples);
        if (groups.Count == 0) return null;

        var titles = ReadPositionTitles(positions);
        var rules = BuildRules(groups, titles);

        // The code limit is applied before the size limit: the sections are rendered from the rules that
        // survive both, so the header never reports a code the file does not document.
        var limited = groups.Count > options.MaxCodes ? rules.Take(options.MaxCodes).ToList() : rules;
        var included = limited.Count;
        string content;

        while (true)
        {
            var rendered = included == limited.Count ? limited : limited.Take(included).ToList();
            content = Compose(rendered, groups.Count, documentTitle, builtAt, options);

            if (content.Length <= options.MaxCharacters || included <= 1) break;

            included--;
        }

        // A single rule larger than the whole limit is cut as a last resort; the file still gets its
        // truncation note, so a cut file never reads as complete.
        var cut = content.Length > options.MaxCharacters;
        if (cut) content = Cut(content, options.MaxCharacters);

        var renderedRules = included == limited.Count ? limited : limited.Take(included).ToList();

        return new ModelContextFile(
            FileNameFor(documentTitle),
            content,
            renderedRules.Count,
            renderedRules.Sum(rule => rule.TypeCount),
            renderedRules.Sum(rule => rule.InstanceCount),
            isComplete: renderedRules.Count == groups.Count && !cut);
    }

    /// <summary>
    ///     Gets the name the rules are saved under, both in the shared «Контексты моделей» folder and in
    ///     the document's project context: the active document title mapped to a single file component
    ///     plus the markdown extension. A long title is trimmed and hashed with the extension kept, so
    ///     the file is listed and attached under the same name everywhere. A document without a
    ///     readable title keeps the stable default name.
    /// </summary>
    /// <param name="documentTitle">The title of the active document, or <see langword="null" />.</param>
    /// <returns>
    ///     The document-specific <c>.md</c> file name, or
    ///     <see cref="ModelContextOptions.DefaultFileName" /> when the title is empty.
    /// </returns>
    public static string FileNameFor(string? documentTitle)
    {
        var title = Clean(documentTitle);
        return title.Length == 0
            ? ModelContextOptions.DefaultFileName
            : LibraryFileNames.SanitizeWithExtension(title, ModelContextOptions.FileExtension);
    }

    /// <summary>
    ///     Groups the samples by their trimmed code, skipping the samples without a code, and returns
    ///     the groups in the ordinal code order: the file (and the AI reading it) sees a stable rule
    ///     list, whatever order the collector produced.
    /// </summary>
    private static List<CodeGroup> GroupByCode(IEnumerable<ModelContextSample> samples)
    {
        var byCode = new Dictionary<string, List<ModelContextSample>>(StringComparer.Ordinal);

        foreach (var sample in samples)
        {
            if (sample is null) continue;

            var code = Clean(sample.Descriptor.CurrentTypeCode);
            if (code.Length == 0) continue;

            if (!byCode.TryGetValue(code, out var list))
            {
                list = new List<ModelContextSample>();
                byCode.Add(code, list);
            }

            list.Add(sample);
        }

        return byCode
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new CodeGroup(pair.Key, pair.Value))
            .ToList();
    }

    /// <summary>
    ///     Reads the code titles from the working-set positions: the position title is the name the user
    ///     sees. The first position of a code wins, so a duplicated code does not alternate its name.
    /// </summary>
    private static Dictionary<string, string> ReadPositionTitles(IReadOnlyList<ClassifierPosition>? positions)
    {
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        if (positions is null) return titles;

        foreach (var position in positions)
        {
            if (position is null) continue;

            var code = Clean(position.Code);
            if (code.Length == 0 || titles.ContainsKey(code)) continue;

            var title = Clean(position.Title);
            if (title.Length > 0) titles.Add(code, title);
        }

        return titles;
    }

    /// <summary>
    ///     Synthesizes one rule per code. The keyword and confusion analysis needs the whole model, so
    ///     the rules are built from every group first and only rendered under the limits later.
    /// </summary>
    private static List<CodeRule> BuildRules(
        IReadOnlyList<CodeGroup> groups,
        IReadOnlyDictionary<string, string> positionTitles)
    {
        var tokensByCode = groups.ToDictionary(
            group => group.Code,
            CollectTokens,
            StringComparer.Ordinal);

        var rules = new List<CodeRule>(groups.Count);

        foreach (var group in groups)
        {
            var categories = CollectCategories(group);
            var families = CollectFamilies(group);
            var materials = CollectMaterials(group);
            var keywords = CollectKeywords(group.Code, groups, tokensByCode);

            rules.Add(new CodeRule(
                group.Code,
                ResolveTitle(group, positionTitles),
                group.Samples,
                group.InstanceCount,
                categories,
                families,
                CollectTypePatterns(group),
                keywords,
                materials,
                ReadThicknessRange(group.Samples),
                CollectCategoryKeys(group),
                CollectFamilyKeys(group),
                new HashSet<string>(materials, StringComparer.Ordinal)));
        }

        foreach (var rule in rules) CollectConfusions(rule, rules);

        return rules;
    }

    private static string ResolveTitle(CodeGroup group, IReadOnlyDictionary<string, string> positionTitles)
    {
        if (positionTitles.TryGetValue(group.Code, out var positionTitle))
            return TruncateTitle(positionTitle);

        var description = group.Samples
            .Select(sample => Clean(sample.CodeDescription))
            .Where(value => value.Length > 0)
            .OrderBy(value => value, StringComparer.Ordinal)
            .FirstOrDefault();

        return description is null ? string.Empty : TruncateTitle(description);
    }

    private static string TruncateTitle(string title) =>
        title.Length <= MaxTitleLength ? title : title.Substring(0, MaxTitleLength).TrimEnd() + "…";

    private static List<string> CollectCategories(CodeGroup group) =>
        DistinctSorted(group.Samples.Select(sample => FormatCategory(sample.Descriptor)));

    private static HashSet<string> CollectCategoryKeys(CodeGroup group) =>
        DistinctSet(group.Samples.Select(sample => Clean(sample.Descriptor.Category)));

    private static List<string> CollectFamilies(CodeGroup group) =>
        DistinctSorted(group.Samples.Select(sample => Clean(sample.Descriptor.FamilyName)));

    private static HashSet<string> CollectFamilyKeys(CodeGroup group) =>
        DistinctSet(group.Samples.Select(sample => Clean(sample.Descriptor.FamilyName)));

    private static List<string> CollectMaterials(CodeGroup group) =>
        DistinctSorted(group.Samples.SelectMany(sample => sample.Descriptor.Materials));

    /// <summary>
    ///     Formats the category of a rule: the display name with the <c>BuiltInCategory</c> key, because
    ///     the prompt identifies categories by that key; a custom category without a built-in id falls
    ///     back to the key read from the descriptor.
    /// </summary>
    private static string FormatCategory(ElementDescriptor descriptor)
    {
        var key = Clean(descriptor.Category);
        var name = Clean(descriptor.CategoryDisplayName);

        if (key.Length == 0) return name;
        if (name.Length == 0 || string.Equals(name, key, StringComparison.Ordinal)) return key;

        return $"«{name}» ({key})";
    }

    /// <summary>
    ///     Splits the type names of the code into lowercase alphanumeric tokens: the raw material for the
    ///     keyword rule.
    /// </summary>
    private static HashSet<string> CollectTokens(CodeGroup group)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);

        foreach (var sample in group.Samples) AddTokens(tokens, sample.Descriptor.TypeName);

        return tokens;
    }

    private static void AddTokens(HashSet<string> tokens, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;

        var buffer = new StringBuilder();

        foreach (var character in value!)
        {
            if (char.IsLetterOrDigit(character))
            {
                buffer.Append(character);
                continue;
            }

            AddToken(tokens, buffer);
            buffer.Clear();
        }

        AddToken(tokens, buffer);
    }

    private static void AddToken(HashSet<string> tokens, StringBuilder buffer)
    {
        if (buffer.Length < MinKeywordLength) return;

        // A token that starts with a digit is a size («10мм», «2700»), not a word that names the
        // element; the keyword list keeps only words.
        if (char.IsDigit(buffer[0])) return;

        tokens.Add(buffer.ToString().ToLowerInvariant());
    }

    /// <summary>
    ///     Keeps the tokens that no other code of the model has: those are the words that identify this
    ///     rule instead of the category they share with the neighbours.
    /// </summary>
    private static List<string> CollectKeywords(
        string code,
        IReadOnlyList<CodeGroup> groups,
        IReadOnlyDictionary<string, HashSet<string>> tokensByCode)
    {
        var own = tokensByCode[code];
        if (own.Count == 0) return new List<string>();

        var keywords = new List<string>();

        foreach (var token in own)
        {
            var shared = false;

            foreach (var group in groups)
            {
                if (string.Equals(group.Code, code, StringComparison.Ordinal)) continue;
                if (!tokensByCode[group.Code].Contains(token)) continue;

                shared = true;
                break;
            }

            if (!shared) keywords.Add(token);
        }

        keywords.Sort(StringComparer.Ordinal);
        return keywords;
    }

    /// <summary>
    ///     Derives the type patterns of the code, family by family. A family splits into prefix groups
    ///     first, then into groups sharing a meaningful word, and only the types that fit neither are
    ///     listed by name — a mixed family contributes several patterns instead of losing half of its
    ///     types behind one name. Every list is ordinal-ordered, so the same model yields the same rule.
    /// </summary>
    private static List<string> CollectTypePatterns(CodeGroup group)
    {
        var byFamily = group.Samples
            .Select(sample => (
                Family: Clean(sample.Descriptor.FamilyName),
                Type: Clean(sample.Descriptor.TypeName)))
            .Where(pair => pair.Type.Length > 0)
            .GroupBy(pair => pair.Family, StringComparer.Ordinal)
            .OrderBy(family => family.Key, StringComparer.Ordinal);

        var patterns = new List<string>();

        foreach (var family in byFamily)
        {
            var types = family
                .Select(pair => pair.Type)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(type => type, StringComparer.Ordinal)
                .ToList();

            patterns.AddRange(FormatFamilyPatterns(types));
        }

        return patterns;
    }

    private static List<string> FormatFamilyPatterns(IReadOnlyList<string> types)
    {
        if (types.Count == 0) return new List<string>();
        if (types.Count == 1) return new List<string> { FormatTypeName(types[0]) };

        var entries = new List<PatternEntry>();
        var remaining = new List<string>(types);

        AddPrefixPatterns(remaining, entries);
        AddTokenPatterns(remaining, entries);
        AddFallbackNames(remaining, entries);

        return entries
            .OrderBy(entry => entry.Anchor, StringComparer.Ordinal)
            .Select(entry => entry.Text)
            .ToList();
    }

    /// <summary>
    ///     Groups the types that share a prefix of at least four characters. The longest common prefix
    ///     of all remaining types is taken first, so a mixed family splits at its strongest prefix
    ///     instead of degrading every type to a plain name.
    /// </summary>
    private static void AddPrefixPatterns(List<string> remaining, List<PatternEntry> entries)
    {
        while (remaining.Count >= 2)
        {
            var bestLength = 0;
            var bestLeft = 0;

            for (var left = 0; left < remaining.Count; left++)
            {
                for (var right = left + 1; right < remaining.Count; right++)
                {
                    var length = CommonPrefixLength(remaining[left], remaining[right]);
                    if (length <= bestLength) continue;

                    bestLength = length;
                    bestLeft = left;
                }
            }

            if (bestLength < MinPatternPrefixLength) return;

            var rawPrefix = remaining[bestLeft].Substring(0, bestLength);
            var covered = remaining
                .Where(type => type.StartsWith(rawPrefix, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var prefix = TrimPatternPrefix(rawPrefix, covered);
            if (prefix.Length < MinPatternPrefixLength) return;

            entries.Add(new PatternEntry(FormatTypeName(prefix + "*"), covered[0]));
            var coveredSet = new HashSet<string>(covered, StringComparer.Ordinal);
            remaining.RemoveAll(coveredSet.Contains);
        }
    }

    /// <summary>
    ///     Groups the types that share a meaningful word: «Вн_Газобетон_100» and
    ///     «Нр_Газобетон_200» have no usable prefix, but the common word «Газобетон» yields the
    ///     pattern «*Газобетон*».
    /// </summary>
    private static void AddTokenPatterns(List<string> remaining, List<PatternEntry> entries)
    {
        while (remaining.Count >= 2)
        {
            var tokenCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var type in remaining)
            {
                foreach (var token in ReadPatternTokens(type).Keys)
                    tokenCounts[token] = tokenCounts.TryGetValue(token, out var count) ? count + 1 : 1;
            }

            string? bestToken = null;
            var bestCount = 1;

            foreach (var pair in tokenCounts)
            {
                if (pair.Value < 2) continue;
                if (bestToken is not null && !IsBetterPatternToken(pair.Key, pair.Value, bestToken, bestCount)) continue;

                bestToken = pair.Key;
                bestCount = pair.Value;
            }

            if (bestToken is null) return;

            var group = remaining
                .Where(type => ReadPatternTokens(type).ContainsKey(bestToken))
                .ToList();
            var tokens = CommonPatternTokens(group);
            entries.Add(new PatternEntry(FormatTypeName("*" + string.Join("*", tokens) + "*"), group[0]));
            var groupSet = new HashSet<string>(group, StringComparer.Ordinal);
            remaining.RemoveAll(groupSet.Contains);
        }
    }

    /// <summary>
    ///     Lists the types that neither a prefix nor a token covers: up to five plain names, and the
    ///     ellipsis only when a sixth name really exists.
    /// </summary>
    private static void AddFallbackNames(List<string> remaining, List<PatternEntry> entries)
    {
        if (remaining.Count == 0) return;

        var names = remaining.Select(FormatTypeName).ToList();
        var shown = names.Take(MaxFallbackTypeNames).ToList();
        var text = string.Join(", ", shown);

        if (names.Count > shown.Count) text += ", …";

        entries.Add(new PatternEntry(text, remaining[0]));
    }

    private static string FormatTypeName(string name) => $"`{name}`";

    /// <summary>
    ///     Cuts the common prefix at the last token separator: «Вн_ГКЛ_100» and «Вн_ГКЛ_125» share
    ///     «Вн_ГКЛ_1», which would match a type that does not exist, so the pattern keeps the complete
    ///     «Вн_ГКЛ_» token. A prefix that is a whole type name already ends at a token boundary.
    /// </summary>
    private static string TrimPatternPrefix(string prefix, IReadOnlyList<string> types)
    {
        if (prefix.Length == 0) return prefix;
        if (types.Any(type => string.Equals(type, prefix, StringComparison.OrdinalIgnoreCase))) return prefix;

        var boundary = prefix.LastIndexOfAny(PatternSeparators);
        if (boundary >= 0) prefix = prefix.Substring(0, boundary + 1);

        return prefix.TrimEnd(' ');
    }

    private static int CommonPrefixLength(string left, string right)
    {
        var length = 0;
        var max = Math.Min(left.Length, right.Length);

        while (length < max && char.ToUpperInvariant(left[length]) == char.ToUpperInvariant(right[length]))
            length++;

        return length;
    }

    /// <summary>
    ///     Reads the words of a type name that may identify the rule: letter-initial tokens of at least
    ///     four characters, without the service prefixes of the project naming (<c>ud</c>, <c>вн</c>,
    ///     <c>нр</c>). Sizes such as «100» are skipped, exactly as in the keyword list.
    /// </summary>
    private static Dictionary<string, string> ReadPatternTokens(string typeName)
    {
        var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var buffer = new StringBuilder();

        foreach (var character in typeName)
        {
            if (char.IsLetterOrDigit(character))
            {
                buffer.Append(character);
                continue;
            }

            AddPatternToken(tokens, buffer);
            buffer.Clear();
        }

        AddPatternToken(tokens, buffer);
        return tokens;
    }

    private static void AddPatternToken(Dictionary<string, string> tokens, StringBuilder buffer)
    {
        if (buffer.Length < MinKeywordLength) return;
        if (char.IsDigit(buffer[0])) return;

        var original = buffer.ToString();
        var token = original.ToLowerInvariant();
        if (IsServicePatternToken(token)) return;

        if (!tokens.ContainsKey(token)) tokens.Add(token, original);
    }

    private static bool IsServicePatternToken(string token)
    {
        foreach (var serviceToken in ServicePatternTokens)
        {
            if (string.Equals(token, serviceToken, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    private static bool IsBetterPatternToken(string token, int count, string bestToken, int bestCount)
    {
        if (count != bestCount) return count > bestCount;
        if (token.Length != bestToken.Length) return token.Length > bestToken.Length;

        return string.CompareOrdinal(token, bestToken) < 0;
    }

    /// <summary>
    ///     Keeps the words every type of the group shares, longest first: they form the token pattern.
    /// </summary>
    private static List<string> CommonPatternTokens(IReadOnlyList<string> group)
    {
        var first = ReadPatternTokens(group[0]);
        var common = new List<KeyValuePair<string, string>>();

        foreach (var pair in first)
        {
            var shared = true;

            for (var index = 1; index < group.Count; index++)
            {
                if (ReadPatternTokens(group[index]).ContainsKey(pair.Key)) continue;

                shared = false;
                break;
            }

            if (shared) common.Add(pair);
        }

        return common
            .OrderByDescending(entry => entry.Key.Length)
            .ThenBy(entry => entry.Key, StringComparer.Ordinal)
            .Take(MaxPatternTokens)
            .Select(entry => entry.Value)
            .ToList();
    }

    /// <summary>
    ///     Reads the smallest and the largest thickness from the geometry summary of the code's types, so
    ///     the rule carries a physically meaningful range for plates, linings and profiles. The summary
    ///     is preformatted by the Revit layer, so the value is parsed from the text. A value above
    ///     <see cref="MaxThicknessMillimeters" /> is the smallest bounding-box dimension of a panel or a
    ///     profile, not a layer thickness, and is left out.
    /// </summary>
    private static string? ReadThicknessRange(IReadOnlyList<ModelContextSample> samples)
    {
        var values = new List<double>();

        foreach (var sample in samples)
        {
            var summary = sample.Descriptor.GeometrySummary;
            if (string.IsNullOrEmpty(summary)) continue;

            var match = ThicknessMillimetersRegex.Match(summary);
            if (!match.Success) continue;

            var text = match.Groups[1].Value.Replace(',', '.');
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) continue;
            if (value <= 0 || value > MaxThicknessMillimeters) continue;

            values.Add(value);
        }

        if (values.Count == 0) return null;

        var min = values.Min();
        var max = values.Max();
        var minText = FormatMillimeters(min);

        return min == max
            ? minText + " мм"
            : minText + "–" + FormatMillimeters(max) + " мм";
    }

    private static string FormatMillimeters(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    ///     Adds the «не путать с» hints: the codes of the model that share a category or a family with
    ///     this rule, ranked by the strength of the overlap. Each hint states what tells the two apart —
    ///     the materials or the keywords that only one side has.
    /// </summary>
    private static void CollectConfusions(CodeRule rule, IReadOnlyList<CodeRule> rules)
    {
        var candidates = new List<(CodeRule Other, int Weight)>();

        foreach (var other in rules)
        {
            if (ReferenceEquals(other, rule)) continue;

            var sharedFamilies = rule.FamilyKeys.Intersect(other.FamilyKeys, StringComparer.Ordinal).Count();
            var sharedCategories = rule.CategoryKeys.Intersect(other.CategoryKeys, StringComparer.Ordinal).Count();
            if (sharedFamilies == 0 && sharedCategories == 0) continue;

            candidates.Add((other, sharedFamilies * 2 + sharedCategories));
        }

        candidates.Sort((left, right) =>
        {
            var byWeight = right.Weight.CompareTo(left.Weight);
            return byWeight != 0 ? byWeight : string.CompareOrdinal(left.Other.Code, right.Other.Code);
        });

        foreach (var candidate in candidates.Take(MaxRuleConfusions))
            rule.Confusions.Add(new ConfusionRule(candidate.Other.Code, candidate.Other.Title, BuildConfusionHint(rule, candidate.Other)));
    }

    private static string BuildConfusionHint(CodeRule rule, CodeRule other)
    {
        var materialsHere = rule.Materials
            .Where(material => !other.MaterialSet.Contains(material))
            .Take(MaxHintValues)
            .ToList();
        var materialsThere = other.Materials
            .Where(material => !rule.MaterialSet.Contains(material))
            .Take(MaxHintValues)
            .ToList();

        if (materialsHere.Count > 0 || materialsThere.Count > 0)
            return $"здесь материалы — {ShowHintValues(materialsHere)}; у {other.Code} — {ShowHintValues(materialsThere)}.";

        var keywordsHere = rule.Keywords.Take(MaxHintValues).ToList();
        var keywordsThere = other.Keywords.Take(MaxHintValues).ToList();

        if (keywordsHere.Count > 0 || keywordsThere.Count > 0)
            return $"здесь ключевые слова — {ShowHintValues(keywordsHere)}; у {other.Code} — {ShowHintValues(keywordsThere)}.";

        return "пересекается по категории или семейству; различайте по описанию позиции.";
    }

    private static string ShowHintValues(IReadOnlyList<string> values) =>
        values.Count == 0 ? "нет" : string.Join(", ", values);

    /// <summary>
    ///     Renders the whole file for the rules that fit the limits. The header reports the counts of
    ///     exactly these rules, so the summary and the sections never disagree.
    /// </summary>
    private static string Compose(
        IReadOnlyList<CodeRule> rules,
        int totalGroupCount,
        string? documentTitle,
        DateTime builtAt,
        ModelContextOptions options)
    {
        var typeCount = rules.Sum(rule => rule.TypeCount);
        var instanceCount = rules.Sum(rule => rule.InstanceCount);
        var builder = new StringBuilder(rules.Count * 900 + 2000);

        builder.Append("# Правила назначения кодов ").AppendLine(DocumentPhrase(documentTitle));
        builder.AppendLine();
        builder.Append("Файл создан плагином «Назначатель класса» ");
        builder.Append(builtAt.ToString(OutputDateFormat, CultureInfo.InvariantCulture));
        builder.Append(' ').Append(DocumentPhrase(documentTitle)).AppendLine(".");
        builder.Append("Правила выведены из текущей параметризации модели: типов ")
            .Append(typeCount.ToString(CultureInfo.InvariantCulture))
            .Append(", экземпляров ").Append(instanceCount.ToString(CultureInfo.InvariantCulture))
            .Append(", кодов ").Append(rules.Count.ToString(CultureInfo.InvariantCulture)).AppendLine(".");
        builder.AppendLine(
            "Файл предназначен для назначения кодов в других файлах этого объекта: сначала правила по кодам, в конце — примеры, по которым они выведены.");
        builder.AppendLine();
        builder.AppendLine("## Как пользоваться правилами");
        builder.AppendLine();
        builder.AppendLine(
            "- Правило применяй к типам, у которых совпадают категория и семейство/типоразмер: чем больше признаков совпало, тем специфичнее правило и тем выше его приоритет.");
        builder.AppendLine(
            "- Код бери только из списка позиций классификатора в запросе: правила не расширяют этот список.");
        builder.AppendLine(
            "- Правила не заменяют описания позиций: при конфликте следуй описанию позиции и инструкции заказчика.");
        builder.AppendLine(
            "- Семейство, типоразмер и материалы — данные идентификации проекта: в именах зашифрованы назначение и материал (Вн/Нр, КР/АР, ГКЛ, Бетон, Кирпич, Ламель, Остекление).");
        builder.AppendLine(
            "- Ключевые слова — подсказка для поиска типа по имени; совпадение слова сильнее общего совпадения категории.");
        builder.AppendLine(
            "- Геометрия и толщина подтверждают роль элемента (тонкий слой — отделка, профиль — облицовка), но решают вместе с материалами и семейством.");
        builder.AppendLine(
            "- Если ни одно правило не подошло — выбирай по описанию позиции и данным элемента.");
        builder.AppendLine();
        builder.AppendLine(RulesHeader);

        foreach (var rule in rules)
        {
            builder.AppendLine();
            AppendRule(builder, rule, options);
        }

        builder.AppendLine();
        builder.AppendLine(ExamplesHeader);
        builder.AppendLine();
        builder.AppendLine(
            "Здесь — конкретные типы модели, по которым выведены правила; используй их как образцы, а не как список для копирования (меньше акцент на именах, больше — на правилах выше).");

        foreach (var rule in rules)
        {
            builder.AppendLine();
            AppendExample(builder, rule, options);
        }

        if (rules.Count < totalGroupCount)
        {
            builder.AppendLine();
            builder.AppendLine(
                $"{TruncationPrefix} показаны первые {rules.Count.ToString(CultureInfo.InvariantCulture)} из {totalGroupCount.ToString(CultureInfo.InvariantCulture)} кодов]");
        }

        return builder.ToString();
    }

    private static void AppendRule(StringBuilder builder, CodeRule rule, ModelContextOptions options)
    {
        AppendCodeHeading(builder, rule);
        builder.Append(" (").Append(rule.TypeCount.ToString(CultureInfo.InvariantCulture))
            .Append(' ').Append(TypesWord(rule.TypeCount))
            .Append(", ").Append(rule.InstanceCount.ToString(CultureInfo.InvariantCulture))
            .AppendLine(" экз.)");

        builder.Append("- Категории: ").AppendLine(
            rule.Categories.Count == 0 ? EmptyCell : string.Join("; ", rule.Categories));

        if (rule.Families.Count > 0)
        {
            builder.Append("- Семейства: ").AppendLine(JoinCapped(
                rule.Families.Select(family => $"«{family}»").ToList(),
                MaxRuleFamilyNames,
                ", и ещё {0}"));
        }

        if (rule.TypePatterns.Count > 0)
        {
            builder.Append("- Типоразмеры: ").AppendLine(
                JoinCapped(rule.TypePatterns, options.MaxTypesPerCode, ", и ещё {0}"));
        }

        if (rule.Keywords.Count > 0)
        {
            builder.Append("- Ключевые слова: ").AppendLine(
                JoinCapped(rule.Keywords, MaxRuleKeywords, ", …"));
        }

        if (rule.Materials.Count > 0)
        {
            builder.Append("- Материалы: ").AppendLine(
                JoinCapped(rule.Materials, MaxRuleMaterialNames, ", …"));
        }

        if (rule.Thickness is not null)
            builder.Append("- Толщина: ").AppendLine(rule.Thickness);

        foreach (var confusion in rule.Confusions)
        {
            builder.Append("- Не путать с ").Append(confusion.Code);
            if (confusion.Title.Length > 0) builder.Append(" «").Append(confusion.Title).Append('»');
            builder.Append(": ").AppendLine(confusion.Hint);
        }
    }

    /// <summary>
    ///     Renders the reference examples of one code: the concrete types the rule was derived from, in
    ///     the readable form of the previous version of the file. The examples follow the rules, so the
    ///     AI treats them as evidence rather than as a naming convention.
    /// </summary>
    private static void AppendExample(StringBuilder builder, CodeRule rule, ModelContextOptions options)
    {
        AppendCodeHeading(builder, rule);
        builder.AppendLine();
        builder.Append("- Типов: ").Append(rule.TypeCount.ToString(CultureInfo.InvariantCulture))
            .Append(", экземпляров: ").AppendLine(rule.InstanceCount.ToString(CultureInfo.InvariantCulture));

        var familyTypes = FormatFamilyTypes(rule.Samples, options);
        if (familyTypes.Length > 0)
            builder.Append("- Семейства и типоразмеры: ").AppendLine(familyTypes);

        var materials = FormatValues(rule.Samples, sample => sample.Descriptor.Materials, MaxExampleMaterialNames);
        if (materials.Length > 0)
            builder.Append("- Материалы: ").AppendLine(materials);

        var dimensions = FormatDimensions(rule.Samples);
        if (dimensions.Length > 0)
            builder.Append("- Габариты: ").AppendLine(dimensions);
    }

    private static void AppendCodeHeading(StringBuilder builder, CodeRule rule)
    {
        builder.Append("### ").Append(rule.Code);

        if (rule.Title.Length > 0) builder.Append(" — ").Append(rule.Title);
    }

    /// <summary>
    ///     Formats the family/type line of the reference examples: one entry per family with its type
    ///     names, capped by <see cref="ModelContextOptions.MaxTypesPerCode" />; the rest is reported as a
    ///     count instead of silently disappearing.
    /// </summary>
    private static string FormatFamilyTypes(
        IReadOnlyList<ModelContextSample> samples,
        ModelContextOptions options)
    {
        var pairs = samples
            .Select(sample => (
                Family: Clean(sample.Descriptor.FamilyName),
                Type: Clean(sample.Descriptor.TypeName)))
            .Where(pair => pair.Family.Length > 0 || pair.Type.Length > 0)
            .Distinct()
            .OrderBy(pair => pair.Family, StringComparer.Ordinal)
            .ThenBy(pair => pair.Type, StringComparer.Ordinal)
            .ToList();

        if (pairs.Count == 0) return string.Empty;

        var shown = pairs.Take(options.MaxTypesPerCode).ToList();
        var text = string.Join("; ", shown
            .GroupBy(pair => pair.Family)
            .Select(family => FormatFamily(family.Key, family.Select(pair => pair.Type).ToList())));

        var omitted = pairs.Count - shown.Count;
        return omitted == 0 ? text : text + $"; и ещё {omitted.ToString(CultureInfo.InvariantCulture)} типов";
    }

    private static string FormatFamily(string family, IReadOnlyList<string> types)
    {
        var names = types.Where(type => type.Length > 0).Select(type => $"«{type}»").ToList();
        var typeText = string.Join(", ", names);

        if (family.Length == 0) return typeText;
        if (typeText.Length == 0) return $"«{family}»";

        return $"«{family}»: {typeText}";
    }

    /// <summary>
    ///     Joins the distinct values of one descriptor field in the ordinal order, capped; the ellipsis
    ///     marks values left out.
    /// </summary>
    private static string FormatValues(
        IReadOnlyList<ModelContextSample> samples,
        Func<ModelContextSample, IReadOnlyList<string>> selector,
        int limit)
    {
        var values = DistinctSorted(samples.SelectMany(selector));

        return JoinCapped(values, limit, ", …");
    }

    private static string FormatDimensions(IReadOnlyList<ModelContextSample> samples)
    {
        var values = samples
            .Select(sample => CleanValue(sample.Descriptor.BoundingBoxDims))
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToList();

        return JoinCapped(values, MaxDimensionValues, ", …");
    }

    /// <summary>
    ///     Joins up to <paramref name="limit" /> values with a comma and appends the omitted-values suffix
    ///     when the list is longer; <c>{0}</c> in the suffix is replaced with the omitted count.
    /// </summary>
    private static string JoinCapped(IReadOnlyList<string> values, int limit, string omittedSuffix)
    {
        if (values.Count == 0) return string.Empty;

        var shownCount = Math.Min(limit, values.Count);
        var text = string.Join(", ", values.Take(shownCount));

        if (values.Count <= shownCount) return text;

        var omitted = (values.Count - shownCount).ToString(CultureInfo.InvariantCulture);
        return text + string.Format(CultureInfo.InvariantCulture, omittedSuffix, omitted);
    }

    private static string DocumentPhrase(string? documentTitle)
    {
        var title = Clean(documentTitle);
        return title.Length == 0 ? "по модели активного документа" : $"по модели «{title}»";
    }

    private static string TypesWord(int count)
    {
        var lastDigit = count % 10;
        var lastTwoDigits = count % 100;

        if (lastDigit == 1 && lastTwoDigits != 11) return "тип";
        if (lastDigit is >= 2 and <= 4 && (lastTwoDigits < 12 || lastTwoDigits > 14)) return "типа";

        return "типов";
    }

    /// <summary>
    ///     Cuts an oversized file at the last complete line and appends the truncation note, so the
    ///     result always fits the character limit and never ends mid-word.
    /// </summary>
    private static string Cut(string content, int maxCharacters)
    {
        var note = "\n\n[файл сокращён: показана только часть правил и примеров]";
        if (maxCharacters <= note.Length) return note.Substring(0, maxCharacters);

        var budget = maxCharacters - note.Length;
        var lineBreak = content.LastIndexOf('\n', budget - 1);
        var cutAt = lineBreak > 0 ? lineBreak : budget;

        return content.Substring(0, Math.Min(cutAt, content.Length)).TrimEnd() + note;
    }

    private static List<string> DistinctSorted(IEnumerable<string?> values) =>
        values
            .Select(Clean)
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToList();

    private static HashSet<string> DistinctSet(IEnumerable<string?> values) =>
        new(values.Select(Clean).Where(value => value.Length > 0), StringComparer.Ordinal);

    /// <summary>
    ///     Folds any model-provided text into one markdown-safe line: line breaks and other whitespace
    ///     collapse into single spaces and the markdown table, heading and code-span delimiters never
    ///     come from the data.
    /// </summary>
    private static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        var builder = new StringBuilder(value!.Length);
        var pendingSpace = false;

        foreach (var character in value!)
        {
            if (char.IsWhiteSpace(character) || char.IsControl(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character switch
            {
                '|' => '/',
                '`' => '\'',
                _ => character
            });
        }

        return builder.ToString();
    }

    /// <summary>Reads a descriptor value, reading the «—» placeholder of an unreadable field as empty.</summary>
    private static string CleanValue(string? value)
    {
        var cleaned = Clean(value);
        return string.Equals(cleaned, EmptyCell, StringComparison.Ordinal) ? string.Empty : cleaned;
    }

    /// <summary>One rendered type pattern and the first type name it covers: the pattern order key.</summary>
    private sealed class PatternEntry
    {
        public PatternEntry(string text, string anchor)
        {
            Text = text;
            Anchor = anchor;
        }

        public string Text { get; }

        public string Anchor { get; }
    }

    /// <summary>One code and the types that carry it: the unit of a rule and of a reference example.</summary>
    private sealed class CodeGroup
    {
        public CodeGroup(string code, IReadOnlyList<ModelContextSample> samples)
        {
            Code = code;
            Samples = samples;
        }

        public string Code { get; }

        public IReadOnlyList<ModelContextSample> Samples { get; }

        public int InstanceCount
        {
            get
            {
                var total = 0;
                foreach (var sample in Samples) total += sample.InstanceCount;

                return total;
            }
        }
    }

    /// <summary>The synthesized rule of one code plus the raw sets the confusion hints are ranked by.</summary>
    private sealed class CodeRule
    {
        public CodeRule(
            string code,
            string title,
            IReadOnlyList<ModelContextSample> samples,
            int instanceCount,
            IReadOnlyList<string> categories,
            IReadOnlyList<string> families,
            IReadOnlyList<string> typePatterns,
            IReadOnlyList<string> keywords,
            IReadOnlyList<string> materials,
            string? thickness,
            HashSet<string> categoryKeys,
            HashSet<string> familyKeys,
            HashSet<string> materialSet)
        {
            Code = code;
            Title = title;
            Samples = samples;
            InstanceCount = instanceCount;
            Categories = categories;
            Families = families;
            TypePatterns = typePatterns;
            Keywords = keywords;
            Materials = materials;
            Thickness = thickness;
            CategoryKeys = categoryKeys;
            FamilyKeys = familyKeys;
            MaterialSet = materialSet;
        }

        public string Code { get; }

        public string Title { get; }

        public IReadOnlyList<ModelContextSample> Samples { get; }

        public int InstanceCount { get; }

        public int TypeCount => Samples.Count;

        public IReadOnlyList<string> Categories { get; }

        public IReadOnlyList<string> Families { get; }

        public IReadOnlyList<string> TypePatterns { get; }

        public IReadOnlyList<string> Keywords { get; }

        public IReadOnlyList<string> Materials { get; }

        public string? Thickness { get; }

        public HashSet<string> CategoryKeys { get; }

        public HashSet<string> FamilyKeys { get; }

        public HashSet<string> MaterialSet { get; }

        public List<ConfusionRule> Confusions { get; } = new();
    }

    /// <summary>One «не путать с» hint: the other code, its title and what tells the two apart.</summary>
    private sealed class ConfusionRule
    {
        public ConfusionRule(string code, string title, string hint)
        {
            Code = code;
            Title = title;
            Hint = hint;
        }

        public string Code { get; }

        public string Title { get; }

        public string Hint { get; }
    }
}
