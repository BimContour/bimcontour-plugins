using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Serialization;

/// <summary>
///     The shared JSON shape of the assigner library files: camelCase, indented, null members omitted.
/// </summary>
public static class AssignerJson
{
    /// <summary>The schema version written into every library file.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = CreateOptions(writeIndented: true);
    private static readonly JsonSerializerOptions CompactSerializerOptions = CreateOptions(writeIndented: false);

    /// <summary>
    ///     The options every library file is read and written with. The instance is intentionally not
    ///     frozen: an explicit <see cref="JsonSerializerOptions.MakeReadOnly" /> with a
    ///     <c>DefaultJsonTypeInfoResolver</c> is unstable when another add-in has already loaded a
    ///     different <c>System.Text.Json</c> into the Debug Revit process (the static type
    ///     initializer fails). The shared instance must not be mutated — that is a convention here,
    ///     not a runtime guard.
    /// </summary>
    public static JsonSerializerOptions Options => SerializerOptions;

    /// <summary>
    ///     The same shape as <see cref="Options" /> without indentation, used for payloads embedded in
    ///     a prompt where every byte counts and line breaks are noise.
    /// </summary>
    public static JsonSerializerOptions CompactOptions => CompactSerializerOptions;

    private static JsonSerializerOptions CreateOptions(bool writeIndented)
    {
        // No explicit TypeInfoResolver, no MakeReadOnly and no custom JavaScriptEncoder: each of
        // them binds to whichever System.Text.Json / System.Text.Encodings.Web the process happened
        // to load first, and the eager static initialization then fails in a shared Revit process
        // (TypeInitializationException). Plain options only — the same shape as the proven
        // TemplateSerializer in ModelInitializator.Core. Non-ASCII text is escaped as \uXXXX, which
        // is valid and acceptable for library files.
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = writeIndented,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
    }

    /// <summary>Serializes a library payload to indented JSON.</summary>
    public static string Serialize<T>(T value)
    {
        return JsonSerializer.Serialize(value, Options);
    }

    /// <summary>
    ///     Deserializes a required library payload. A malformed or empty payload surfaces as
    ///     <see cref="FormatException" /> with the payload description in the message.
    /// </summary>
    public static T Deserialize<T>(string json, string description) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options)
                   ?? throw new FormatException($"{description} is empty");
        }
        catch (JsonException exception)
        {
            throw new FormatException($"{description} is not valid JSON", exception);
        }
    }
}

// The list setters coerce an explicit JSON null back to an empty list: a hand-edited or legacy
// file with "codes": null must read as an empty set instead of crashing the tab.

/// <summary>The on-disk payload of a code library file.</summary>
public sealed class CodeFileDto
{
    private IReadOnlyList<CodeEntry> _codes = Array.Empty<CodeEntry>();

    public int Version { get; set; } = AssignerJson.CurrentVersion;

    public IReadOnlyList<CodeEntry> Codes
    {
        get => _codes;
        set => _codes = value ?? Array.Empty<CodeEntry>();
    }
}

/// <summary>The on-disk payload of a positions library file. The set name is stored alongside the rows.</summary>
public sealed class PositionsFileDto
{
    private IReadOnlyList<ClassifierPosition> _positions = Array.Empty<ClassifierPosition>();

    public int Version { get; set; } = AssignerJson.CurrentVersion;

    public string Name { get; set; } = string.Empty;

    public IReadOnlyList<ClassifierPosition> Positions
    {
        get => _positions;
        set => _positions = value ?? Array.Empty<ClassifierPosition>();
    }
}

/// <summary>The index file of a document's project context folder.</summary>
public sealed class ProjectContextIndexDto
{
    private IReadOnlyList<ProjectContextFile> _files = Array.Empty<ProjectContextFile>();

    public int Version { get; set; } = AssignerJson.CurrentVersion;

    public IReadOnlyList<ProjectContextFile> Files
    {
        get => _files;
        set => _files = value ?? Array.Empty<ProjectContextFile>();
    }
}
