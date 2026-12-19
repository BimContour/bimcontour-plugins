using System.Collections.Generic;

namespace BimContour.Revit.ParameterValidator.Core.Models;

/// <summary>
///     The plugin settings for one document, persisted inside the document's Extensible Storage:
///     the classifier table path, the code parameter name, the placeholder codes, the categories excluded
///     from the validation and whether the detail components are validated.
/// </summary>
public sealed class ValidationSettings
{
    /// <summary>The default placeholder code: «999» — «не классифицировано».</summary>
    public const string DefaultPlaceholderCodes = "999";

    /// <summary>The path to the classifier table workbook; empty when no table is chosen.</summary>
    public string TableFilePath { get; set; } = "";

    /// <summary>The name of the classifier code parameter, read from the element type.</summary>
    public string CodeParameterName { get; set; } = "Код по классификатору";

    /// <summary>
    ///     The placeholder classifier codes that are valid for the elements of any category and are
    ///     never counted as an invalid code (e.g. «999» — «не классифицировано»), separated by a
    ///     comma, semicolon, pipe, space or a line break. Empty means no placeholder codes.
    /// </summary>
    public string PlaceholderCodes { get; set; } = DefaultPlaceholderCodes;

    /// <summary>The element ids of the categories excluded from the validation.</summary>
    public List<long> ExcludedCategoryIds { get; set; } = new();

    /// <summary>
    ///     Whether the detail components (the «Элементы узлов» category, <c>OST_DetailComponents</c>)
    ///     take part in the validation. Detail components are annotation elements, so the default is
    ///     <see langword="false" />: the analysis covers the model categories only.
    /// </summary>
    public bool ValidateDetailComponents { get; set; }
}
