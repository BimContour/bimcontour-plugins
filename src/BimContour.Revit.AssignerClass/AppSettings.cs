using System;
using System.IO;
using BimContour.Revit.Ui;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.AssignerClass;

/// <summary>
///     User settings persisted by the add-in.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>
    ///     The default root of the code/position/project-context/model-context libraries.
    /// </summary>
    public static string DefaultLibraryPath { get; } = Path.Combine(
        BimContourPaths.ForPlugin("AssignerClass"),
        "Library");

    /// <summary>
    ///     The default OpenAI-compatible endpoint (DeepSeek).
    /// </summary>
    public static string DefaultAiBaseUrl { get; } = "https://api.deepseek.com/v1";

    /// <summary>
    ///     The default chat model (DeepSeek V4.1 Flash).
    /// </summary>
    public static string DefaultAiModel { get; } = "deepseek-flash";

    /// <summary>
    ///     Maps retired DeepSeek model IDs to their current equivalents: the legacy aliases
    ///     <c>deepseek-chat</c>/<c>deepseek-reasoner</c> (retired 2026-07-24) and
    ///     <c>deepseek-v4-flash</c> (retired 2026-09-10) are replaced, so a persisted settings.json
    ///     keeps working after the provider retired the old names. Unknown values pass through
    ///     unchanged: other OpenAI-compatible providers may use any model name.
    /// </summary>
    public static string NormalizeLegacyModelId(string model)
    {
        if (model is null) throw new ArgumentNullException(nameof(model));

        var name = model.Trim();
        return name switch
        {
            "deepseek-chat" => "deepseek-flash",
            "deepseek-v4-flash" => "deepseek-flash",
            "deepseek-reasoner" => "deepseek-v4-pro",
            _ => name
        };
    }

    /// <summary>
    ///     The default name of the classifier code parameter.
    /// </summary>
    public static string DefaultParameterName { get; } = "Код по классификатору";

    /// <summary>
    ///     The <c>BuiltInCategory</c> names whose elements are excluded from the AI classification:
    ///     they are not collected into the «Выбор» table, and the stub code «999» is written into
    ///     their types right on collection. The defaults are the auxiliary categories that are never
    ///     classified: sheets (Листы), detail items (Элементы узлов) and curtain wall mullions
    ///     (Импосты витража).
    /// </summary>
    public static IReadOnlyList<string> DefaultExcludedCategories { get; } = new[]
    {
        nameof(BuiltInCategory.OST_Sheets),
        nameof(BuiltInCategory.OST_DetailComponents),
        nameof(BuiltInCategory.OST_CurtainWallMullions)
    };

    public string LibraryPath { get; set; } = DefaultLibraryPath;

    /// <summary>
    ///     OpenAI-compatible API base URL, without the trailing <c>/chat/completions</c>.
    /// </summary>
    public string AiBaseUrl { get; set; } = DefaultAiBaseUrl;

    /// <summary>
    ///     API token. Stored in plain text in the settings file (v1).
    /// </summary>
    public string AiApiKey { get; set; } = string.Empty;

    public string AiModel { get; set; } = DefaultAiModel;

    /// <summary>
    ///     The parameter the assigned code is written to.
    /// </summary>
    public string ParameterName { get; set; } = DefaultParameterName;

    /// <summary>
    ///     Whether a type that already carries another code gets the assigned code written in place.
    ///     When disabled, the plugin duplicates the type as «〈Имя〉 (код X)» and reassigns every
    ///     instance to the duplicate. The classifier works per type and the snapshot covers every
    ///     instance, so the duplicate leaves an unused type and costs a per-instance
    ///     <c>Element.ChangeTypeId</c> — minutes on a large model. Enabled by default.
    /// </summary>
    public bool OverwriteTypeCodes { get; set; } = true;

    /// <summary>
    ///     The categories the user excluded from the AI classification, as <c>BuiltInCategory</c>
    ///     names. Their elements never reach the «Выбор» table; the plugin marks their types with the
    ///     stub code «999» right on collection.
    /// </summary>
    public List<string> ExcludedCategories { get; set; } = new(DefaultExcludedCategories);

    /// <summary>The default number of classification units sent in one AI request.</summary>
    public const int DefaultBatchSize = 50;

    /// <summary>
    ///     The number of classification units sent to the AI in one request: element types in
    ///     type-level mode, elements otherwise. The repeated system message dominates the prompt cost
    ///     of a large run, so fewer, larger requests are several times cheaper.
    /// </summary>
    public int BatchSize { get; set; } = DefaultBatchSize;

    /// <summary>
    ///     The HTTP request timeout for one AI call.
    /// </summary>
    public int RequestTimeoutSeconds { get; set; } = 120;

    /// <summary>
    ///     The largest number of AI requests a run may keep in flight. The pipeline clamps a
    ///     hand-edited settings.json to this value.
    /// </summary>
    public const int MaxAiConcurrency = 8;

    /// <summary>
    ///     The default number of AI requests a run keeps in flight.
    /// </summary>
    public const int DefaultAiConcurrency = 3;

    /// <summary>
    ///     How many AI requests a run keeps in flight at once. Several requests finish a large
    ///     selection faster, but the provider may throttle the rate.
    /// </summary>
    public int AiConcurrency { get; set; } = DefaultAiConcurrency;

    /// <summary>
    ///     How the selection is split into AI requests. <see cref="ModelSizeMode.Large" /> keeps the
    ///     configured batching; <see cref="ModelSizeMode.Small" /> sends a model of up to
    ///     <see cref="SmallModelElementLimit" /> elements as one request.
    /// </summary>
    public ModelSizeMode ModelSizeMode { get; set; } = ModelSizeMode.Large;

    /// <summary>The largest model the single-request mode covers.</summary>
    public const int SmallModelElementLimit = 10_000;
}

/// <summary>
///     The size class of the model picked on the «Настройки» tab. The value is persisted as the
///     enum's number; <see cref="ModelSizeMode.Large" /> is the default for missing or unknown values.
/// </summary>
public enum ModelSizeMode
{
    /// <summary>A model larger than <see cref="AppSettings.SmallModelElementLimit" />: batch as configured.</summary>
    Large,

    /// <summary>A model of up to <see cref="AppSettings.SmallModelElementLimit" /> elements: one request.</summary>
    Small
}
