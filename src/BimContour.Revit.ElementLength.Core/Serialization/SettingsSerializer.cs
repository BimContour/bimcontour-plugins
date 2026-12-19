using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using BimContour.Revit.ElementLength.Core.Definitions;
using BimContour.Revit.ElementLength.Core.Sections;

namespace BimContour.Revit.ElementLength.Core.Serialization;

/// <summary>
///     Serializes <see cref="ElementLengthSettings" /> to and from the JSON string stored in the
///     document's Extensible Storage. The masses are stored by the section group key's text form,
///     never by an element id, so the assignments survive a regrouping and a model change.
/// </summary>
/// <remarks>
///     Uses <see cref="DataContractJsonSerializer" /> (base class library) rather than
///     <c>System.Text.Json</c> so the payload keeps working in a Debug Revit process where other
///     add-ins preload conflicting <c>System.Memory</c>/<c>Microsoft.Bcl.AsyncInterfaces</c> versions.
/// </remarks>
public sealed class SettingsSerializer
{
    /// <summary>Serializes the settings to JSON.</summary>
    public string Serialize(ElementLengthSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        return WriteJson(ToDto(settings));
    }

    /// <summary>
    ///     Deserializes the settings. Returns <see langword="null" /> when the payload is empty or
    ///     malformed, so a corrupt payload can never prevent the plugin from opening.
    /// </summary>
    public ElementLengthSettings? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        var payload = json!;
        try
        {
            var dto = ReadJson<SettingsDto>(payload);
            if (dto is null) return null;

            var massAssignments = (dto.MassAssignments ?? new List<MassAssignmentDto>())
                .Where(assignment => assignment is not null
                                     && !string.IsNullOrWhiteSpace(assignment.GroupKey)
                                     && assignment.MassPerMeterKg > 0.0)
                .Select(assignment =>
                {
                    // Old payloads predate the density column — a missing or non-positive density
                    // means the default steel density.
                    var density = assignment.DensityKgPerCubicMeter > 0.0
                        ? assignment.DensityKgPerCubicMeter
                        : SectionGroup.SteelDensityKgPerCubicMeter;
                    return new GroupMassAssignment(assignment.GroupKey!, assignment.MassPerMeterKg, density);
                })
                .ToList();

            return new ElementLengthSettings(
                dto.MassParameterName ?? string.Empty,
                dto.IncludedCategoryIds ?? new List<long>(),
                massAssignments);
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

    private static SettingsDto ToDto(ElementLengthSettings settings)
    {
        return new SettingsDto
        {
            MassParameterName = settings.MassParameterName,
            IncludedCategoryIds = settings.IncludedCategoryIds.ToList(),
            MassAssignments = settings.MassAssignments
                .Select(assignment => new MassAssignmentDto
                {
                    GroupKey = assignment.GroupKey,
                    MassPerMeterKg = assignment.MassPerMeterKg,
                    DensityKgPerCubicMeter = assignment.DensityKgPerCubicMeter
                })
                .ToList()
        };
    }

    public sealed class SettingsDto
    {
        public string? MassParameterName { get; set; }
        public List<long>? IncludedCategoryIds { get; set; }
        public List<MassAssignmentDto>? MassAssignments { get; set; }
    }

    public sealed class MassAssignmentDto
    {
        public string? GroupKey { get; set; }
        public double MassPerMeterKg { get; set; }
        public double DensityKgPerCubicMeter { get; set; }
    }
}
