using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>
///     One position (article) of the report semantic model: the classifier code, the article text,
///     the report sheet and path hierarchy, the classification rule, and the parameter lists used
///     by a specification of this position.
/// </summary>
public sealed class ReportPosition
{
    private static readonly IReadOnlyList<string> NoPath = Array.Empty<string>();

    /// <summary>Creates a position.</summary>
    public ReportPosition(
        string code,
        string article,
        string group,
        string sheet,
        IReadOnlyList<string>? path,
        bool enabled,
        string unit,
        string measure,
        string formula,
        PositionClassification classification,
        PositionParameters parameters)
    {
        Code = code ?? string.Empty;
        Article = article ?? string.Empty;
        Group = group ?? string.Empty;
        Sheet = sheet ?? string.Empty;
        Path = path ?? NoPath;
        Enabled = enabled;
        Unit = unit ?? string.Empty;
        Measure = measure ?? string.Empty;
        Formula = formula ?? string.Empty;
        Classification = classification ?? throw new ArgumentNullException(nameof(classification));
        Parameters = parameters ?? throw new ArgumentNullException(nameof(parameters));
    }

    /// <summary>The classifier code («1.1.1.1.0»).</summary>
    public string Code { get; }

    /// <summary>The article text.</summary>
    public string Article { get; }

    /// <summary>The top-level report group («Фасад», …).</summary>
    public string Group { get; }

    /// <summary>The report sheet id («general», «monolith», …).</summary>
    public string Sheet { get; }

    /// <summary>The report hierarchy: group → subgroup → type → article.</summary>
    public IReadOnlyList<string> Path { get; }

    /// <summary>Whether the position is enabled in the report.</summary>
    public bool Enabled { get; }

    /// <summary>The measurement unit («м2», «шт», …).</summary>
    public string Unit { get; }

    /// <summary>The measured quantity name («Площадь», «Объем», …).</summary>
    public string Measure { get; }

    /// <summary>The report formula text (kept for display; the plugin does not evaluate it).</summary>
    public string Formula { get; }

    /// <summary>The classification rule.</summary>
    public PositionClassification Classification { get; }

    /// <summary>The parameter lists of the position.</summary>
    public PositionParameters Parameters { get; }

    /// <summary>The display name used by the specification tabs: «code — article».</summary>
    public string DisplayName =>
        Code.Length == 0 ? Article : Article.Length == 0 ? Code : Code + " — " + Article;

    /// <summary>The hierarchy without the top-level group, for tooltips.</summary>
    public string PathText => Path.Count <= 1
        ? Group
        : string.Join(" / ", Path.Skip(1));
}
