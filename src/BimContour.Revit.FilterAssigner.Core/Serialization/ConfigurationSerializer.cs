using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Core.Serialization;

/// <summary>
///     Serializes assignment configurations to and from camelCase JSON with enum values stored as
///     names. Both directions are tolerant: a missing or corrupt payload returns
///     <see langword="null" /> (or an empty list) instead of throwing, so a bad preset must never
///     prevent the plugin window from opening.
/// </summary>
public sealed class ConfigurationSerializer
{
    // Plain options only: no explicit resolver, MakeReadOnly or custom encoder. They bind to
    // whichever System.Text.Json the shared Revit process loaded first and fail during static
    // initialization (see AssignerJson in BimContour.Revit.AssignerClass.Core).
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Serializes a configuration to JSON.</summary>
    public string Serialize(AssignmentConfiguration configuration)
    {
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        return JsonSerializer.Serialize(ToDto(configuration), SerializerOptions);
    }

    /// <summary>
    ///     Deserializes a configuration; returns <see langword="null" /> when the payload is empty,
    ///     malformed, or carries no valid assignment rules.
    /// </summary>
    public AssignmentConfiguration? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            // IsNullOrWhiteSpace carries no NotNullWhen annotation on netstandard2.0.
            var dto = JsonSerializer.Deserialize<ConfigurationDto>(json!, SerializerOptions);
            return ToConfiguration(dto);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Serializes a list of configurations as a JSON array.</summary>
    public string SerializeAll(IReadOnlyList<AssignmentConfiguration> configurations)
    {
        if (configurations is null) throw new ArgumentNullException(nameof(configurations));
        return JsonSerializer.Serialize(configurations.Select(ToDto).ToList(), SerializerOptions);
    }

    /// <summary>
    ///     Deserializes a JSON array of configurations, skipping broken entries. An empty or malformed
    ///     payload reads as an empty list.
    /// </summary>
    public IReadOnlyList<AssignmentConfiguration> DeserializeAll(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<AssignmentConfiguration>();

        try
        {
            var dtos = JsonSerializer.Deserialize<List<ConfigurationDto>>(json!, SerializerOptions);
            if (dtos is null) return Array.Empty<AssignmentConfiguration>();

            return dtos
                .Where(dto => dto is not null)
                .Select(dto => ToConfiguration(dto!))
                .Where(configuration => configuration is not null)
                .Select(configuration => configuration!)
                .ToArray();
        }
        catch (Exception)
        {
            return Array.Empty<AssignmentConfiguration>();
        }
    }

    private static ConfigurationDto ToDto(AssignmentConfiguration configuration)
    {
        return new ConfigurationDto
        {
            Name = configuration.Name,
            Scope = configuration.Scope.ToString(),
            // A filter that cannot be written is omitted; it reads back as "no restriction".
            FilterJson = ElementFilterDefinitionSerializer.Serialize(configuration.Filter),
            ExcludedCategories = configuration.ExcludedCategories.ToList(),
            Rules = configuration.Rules
                .Select(rule => new RuleDto
                {
                    TargetParameterName = rule.TargetParameterName,
                    ConstantValue = rule.ConstantValue,
                    TargetKind = rule.TargetKind.ToString()
                })
                .ToList()
        };
    }

    private static AssignmentConfiguration? ToConfiguration(ConfigurationDto? dto)
    {
        if (dto?.Name is null || string.IsNullOrWhiteSpace(dto.Name)) return null;

        var rules = (dto.Rules ?? new List<RuleDto>())
            .Where(rule => rule is not null)
            .Select(rule => ToRule(rule!))
            .Where(rule => rule is not null)
            .Select(rule => rule!)
            .ToArray();

        // A configuration without rules is invalid: it would select elements but assign nothing.
        if (rules.Length == 0) return null;

        var excludedCategories = dto.ExcludedCategories is null
            ? AssignmentConfiguration.DefaultExcludedCategories
            : dto.ExcludedCategories
                .Where(category => !string.IsNullOrWhiteSpace(category))
                .ToArray();

        // A missing filter field is a legacy payload (no restriction); a present but unreadable one
        // is corruption: silently widening the selection to the whole model would be dangerous.
        var filter = ElementFilterDefinition.Empty;
        if (!string.IsNullOrWhiteSpace(dto.FilterJson))
        {
            var parsed = ElementFilterDefinitionSerializer.Deserialize(dto.FilterJson);
            if (parsed is null) return null;
            filter = parsed;
        }

        if (!TryParseScope(dto.Scope, out var scope)) return null;

        try
        {
            return new AssignmentConfiguration(
                dto.Name,
                scope,
                filter,
                excludedCategories,
                rules);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static AssignmentRule? ToRule(RuleDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.TargetParameterName) ||
            string.IsNullOrWhiteSpace(dto.ConstantValue))
            return null;

        return new AssignmentRule(
            dto.TargetParameterName!,
            dto.ConstantValue!,
            ParseTargetKind(dto.TargetKind));
    }

    /// <summary>
    ///     Reads the scope: an absent field is a legacy payload and reads as the default, an
    ///     unrecognized token rejects the whole configuration.
    /// </summary>
    private static bool TryParseScope(string? value, out AssignmentScope scope)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            scope = AssignmentScope.AllInProject;
            return true;
        }

        return Enum.TryParse(value, true, out scope);
    }

    private static TargetKind ParseTargetKind(string? value)
    {
        return Enum.TryParse(value, true, out TargetKind kind)
            ? kind
            : TargetKind.Instance;
    }

    private sealed class ConfigurationDto
    {
        public string? Name { get; set; }

        public string? Scope { get; set; }

        public string? FilterJson { get; set; }

        public List<string>? ExcludedCategories { get; set; }

        public List<RuleDto>? Rules { get; set; }
    }

    private sealed class RuleDto
    {
        public string? TargetParameterName { get; set; }

        public string? ConstantValue { get; set; }

        public string? TargetKind { get; set; }
    }
}
