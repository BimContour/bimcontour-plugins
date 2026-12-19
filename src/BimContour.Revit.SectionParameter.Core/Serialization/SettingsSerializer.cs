using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using BimContour.Revit.SectionParameter.Core.Definitions;

namespace BimContour.Revit.SectionParameter.Core.Serialization;

/// <summary>
///     Serializes <see cref="SectionParameterSettings" /> to and from the JSON string stored in the
///     document's Extensible Storage. Assignments are stored by the form's stable key, never by name:
///     the name is read from the document, so the settings stay valid when a form is renamed.
/// </summary>
/// <remarks>
///     Uses <see cref="DataContractJsonSerializer" /> (base class library) rather than
///     <c>System.Text.Json</c> so the payload keeps working in a Debug Revit process where other
///     add-ins preload conflicting <c>System.Memory</c>/<c>Microsoft.Bcl.AsyncInterfaces</c> versions.
/// </remarks>
public sealed class SettingsSerializer
{
    /// <summary>Serializes the settings to JSON.</summary>
    public string Serialize(SectionParameterSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        return WriteJson(ToDto(settings));
    }

    /// <summary>
    ///     Deserializes the settings. Returns <see langword="null" /> when the payload is empty or
    ///     malformed, so a corrupt payload can never prevent the plugin from opening. Fields absent
    ///     from an older payload fall back to their defaults; unknown fields of an older payload
    ///     (form names, form family names) are ignored.
    /// </summary>
    public SectionParameterSettings? Deserialize(string? json)
    {
        if (json is null || string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            var dto = ReadJson<SettingsDto>(json);
            if (dto is null) return null;

            var assignments = (dto.FormAssignments ?? new List<AssignmentDto>())
                .Where(assignment => assignment is not null && !string.IsNullOrWhiteSpace(assignment.Key))
                .Select(assignment => new FormAssignment(assignment.Key!, assignment.IsIncluded))
                .ToList();

            return new SectionParameterSettings(
                dto.TargetParameterName ?? string.Empty,
                assignments);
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

    private static SettingsDto ToDto(SectionParameterSettings settings)
    {
        return new SettingsDto
        {
            TargetParameterName = settings.TargetParameterName,
            FormAssignments = settings.FormAssignments
                .Select(assignment => new AssignmentDto
                {
                    Key = assignment.Key,
                    IsIncluded = assignment.IsIncluded
                })
                .ToList()
        };
    }

    public sealed class SettingsDto
    {
        public string? TargetParameterName { get; set; }
        public List<AssignmentDto>? FormAssignments { get; set; }
    }

    public sealed class AssignmentDto
    {
        public string? Key { get; set; }
        public bool IsIncluded { get; set; }
    }
}
