using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using BimContour.Revit.LevelParameter.Core.Definitions;

namespace BimContour.Revit.LevelParameter.Core.Serialization;

/// <summary>
///     Serializes <see cref="LevelParameterSettings" /> to and from the JSON string stored in the
///     document's Extensible Storage. Assignments are stored by the level's stable key, never by name,
///     so the settings stay valid when a level is renamed.
/// </summary>
/// <remarks>
///     Uses <see cref="DataContractJsonSerializer" /> (base class library) rather than
///     <c>System.Text.Json</c> so the payload keeps working in a Debug Revit process where other
///     add-ins preload conflicting <c>System.Memory</c>/<c>Microsoft.Bcl.AsyncInterfaces</c> versions.
/// </remarks>
public sealed class SettingsSerializer
{
    /// <summary>Serializes the settings to JSON.</summary>
    public string Serialize(LevelParameterSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        return WriteJson(ToDto(settings));
    }

    /// <summary>
    ///     Deserializes the settings. Returns <see langword="null" /> when the payload is empty or
    ///     malformed, so a corrupt payload can never prevent the plugin from opening.
    /// </summary>
    public LevelParameterSettings? Deserialize(string? json)
    {
        if (json is null || string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            var dto = ReadJson<SettingsDto>(json);
            if (dto is null) return null;

            // Enum.TryParse also accepts numeric strings ("5"), which would produce an undefined
            // enum value; IsDefined keeps the loaded scope to the two real options.
            var scope = Enum.TryParse(dto.Scope, true, out LevelScope parsedScope)
                        && Enum.IsDefined(typeof(LevelScope), parsedScope)
                ? parsedScope
                : LevelScope.AllInProject;

            var assignments = (dto.Assignments ?? new List<AssignmentDto>())
                .Where(assignment => assignment is not null && !string.IsNullOrWhiteSpace(assignment.Key))
                .Select(assignment => new LevelAssignment(
                    assignment.Key!,
                    assignment.IsIncluded,
                    assignment.Value ?? string.Empty))
                .ToList();

            // Payloads written before the exclusion feature carry no category list.
            var excludedCategoryIds = dto.ExcludedCategoryIds ?? new List<long>();

            // Payloads written before the view-template feature carry no template ids, and payloads
            // written before the filter checkbox carry no flag: both default to the pre-feature
            // behavior (no template, filter applied).
            return new LevelParameterSettings(
                dto.TargetParameterName ?? string.Empty,
                scope,
                assignments,
                excludedCategoryIds,
                dto.PlanTemplateId,
                dto.ThreeDTemplateId,
                dto.PlanApplyFilter ?? true);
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

    private static SettingsDto ToDto(LevelParameterSettings settings)
    {
        return new SettingsDto
        {
            TargetParameterName = settings.TargetParameterName,
            Scope = settings.Scope.ToString(),
            Assignments = settings.Assignments
                .Select(assignment => new AssignmentDto
                {
                    Key = assignment.Key,
                    IsIncluded = assignment.IsIncluded,
                    Value = assignment.Value
                })
                .ToList(),
            ExcludedCategoryIds = settings.ExcludedCategoryIds.ToList(),
            PlanTemplateId = settings.PlanTemplateId,
            ThreeDTemplateId = settings.ThreeDTemplateId,
            PlanApplyFilter = settings.PlanApplyFilter
        };
    }

    public sealed class SettingsDto
    {
        public string? TargetParameterName { get; set; }
        public string? Scope { get; set; }
        public List<AssignmentDto>? Assignments { get; set; }
        public List<long>? ExcludedCategoryIds { get; set; }
        public long? PlanTemplateId { get; set; }
        public long? ThreeDTemplateId { get; set; }

        /// <summary>Nullable, so a payload written before the checkbox is told apart from a stored «off».</summary>
        public bool? PlanApplyFilter { get; set; }
    }

    public sealed class AssignmentDto
    {
        public string? Key { get; set; }
        public bool IsIncluded { get; set; }
        public string? Value { get; set; }
    }
}
