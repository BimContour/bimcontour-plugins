using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using BimContour.Revit.ParameterValidator.Core.Models;

namespace BimContour.Revit.ParameterValidator.Core.Serialization;

/// <summary>
///     Serializes <see cref="ValidationSettings" /> to and from the JSON string stored in the
///     document's Extensible Storage.
/// </summary>
/// <remarks>
///     Uses <see cref="DataContractJsonSerializer" /> (base class library) rather than
///     <c>System.Text.Json</c> so the payload keeps working in a Debug Revit process where other
///     add-ins preload conflicting <c>System.Memory</c>/<c>Microsoft.Bcl.AsyncInterfaces</c> versions.
/// </remarks>
public sealed class ValidationSettingsSerializer
{
    /// <summary>Serializes the settings to JSON.</summary>
    /// <exception cref="ArgumentNullException">The settings are <see langword="null" />.</exception>
    public string Serialize(ValidationSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        return WriteJson(ToDto(settings));
    }

    /// <summary>
    ///     Deserializes the settings. Returns <see langword="null" /> when the payload is empty or
    ///     malformed, so a corrupt payload can never prevent the plugin from opening. Fields absent
    ///     from an older payload fall back to their defaults.
    /// </summary>
    public ValidationSettings? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            var dto = ReadJson<SettingsDto>(json!);
            if (dto is null) return null;

            var settings = new ValidationSettings();
            if (dto.TableFilePath is not null) settings.TableFilePath = dto.TableFilePath;
            if (dto.CodeParameterName is not null) settings.CodeParameterName = dto.CodeParameterName;
            if (dto.PlaceholderCodes is not null) settings.PlaceholderCodes = dto.PlaceholderCodes;
            if (dto.ExcludedCategoryIds is not null)
                settings.ExcludedCategoryIds = dto.ExcludedCategoryIds.ToList();
            settings.ValidateDetailComponents = dto.ValidateDetailComponents;

            return settings;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string WriteJson<T>(T value)
    {
        var serializer = new DataContractJsonSerializer(typeof(T));
        using var stream = new MemoryStream();
        serializer.WriteObject(stream, value);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static T? ReadJson<T>(string json) where T : class
    {
        var serializer = new DataContractJsonSerializer(typeof(T));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return serializer.ReadObject(stream) as T;
    }

    private static SettingsDto ToDto(ValidationSettings settings)
    {
        return new SettingsDto
        {
            TableFilePath = settings.TableFilePath,
            CodeParameterName = settings.CodeParameterName,
            PlaceholderCodes = settings.PlaceholderCodes,
            ExcludedCategoryIds = settings.ExcludedCategoryIds.ToList(),
            ValidateDetailComponents = settings.ValidateDetailComponents
        };
    }

    /// <summary>The JSON payload shape; nullable members distinguish an absent field from an empty one.</summary>
    public sealed class SettingsDto
    {
        /// <summary>The classifier table path.</summary>
        public string? TableFilePath { get; set; }

        /// <summary>The classifier code parameter name.</summary>
        public string? CodeParameterName { get; set; }

        /// <summary>The placeholder codes valid for any category.</summary>
        public string? PlaceholderCodes { get; set; }

        /// <summary>The excluded category ids.</summary>
        public List<long>? ExcludedCategoryIds { get; set; }

        /// <summary>Whether the detail components («Элементы узлов») are validated.</summary>
        public bool ValidateDetailComponents { get; set; }
    }
}
