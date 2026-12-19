using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.Core.Serialization;

/// <summary>
///     Serializes <see cref="TransferOperation" /> presets to and from JSON. Values are stored as
///     portable names, category names and enum strings, never as element ids, so a preset stays valid
///     across documents.
/// </summary>
/// <remarks>
///     Uses <see cref="DataContractJsonSerializer" /> (base class library) rather than
///     <c>System.Text.Json</c> so presets keep working in a Debug Revit process where other add-ins
///     preload conflicting <c>System.Memory</c>/<c>Microsoft.Bcl.AsyncInterfaces</c> versions.
/// </remarks>
public sealed class OperationSerializer
{
    /// <summary>Serializes a single operation to JSON.</summary>
    public string Serialize(TransferOperation operation)
    {
        if (operation is null) throw new ArgumentNullException(nameof(operation));
        return WriteJson(ToDto(operation));
    }

    /// <summary>Deserializes a single operation. Throws <see cref="FormatException" /> on a malformed payload.</summary>
    public TransferOperation Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("JSON is required", nameof(json));

        var dto = ReadJson<OperationDto>(json)
            ?? throw new FormatException("Operation payload is empty");

        return ToOperation(dto);
    }

    /// <summary>Serializes a list of operations as a JSON array.</summary>
    public string SerializeAll(IReadOnlyList<TransferOperation> operations)
    {
        if (operations is null) throw new ArgumentNullException(nameof(operations));
        return WriteJson(operations.Select(ToDto).ToList());
    }

    /// <summary>Deserializes a JSON array of operations, skipping nothing and throwing on malformed input.</summary>
    public IReadOnlyList<TransferOperation> DeserializeAll(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<TransferOperation>();

        var dtos = ReadJson<List<OperationDto>>(json)
            ?? throw new FormatException("Operation payload is empty");

        return dtos.Select(ToOperation).ToList();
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

    private static OperationDto ToDto(TransferOperation operation)
    {
        return new OperationDto
        {
            Name = operation.Name,
            Mode = operation.Mode.ToString(),
            Scope = new ScopeDto
            {
                Kind = operation.Scope.Kind.ToString(),
                Filter = operation.Scope.Filter is null
                    ? null
                    : new FilterDto
                    {
                        Categories = operation.Scope.Filter.Categories.ToList(),
                        Rules = operation.Scope.Filter.Rules.Select(rule => new RuleDto
                        {
                            ParameterName = rule.ParameterName,
                            Operator = rule.Operator.ToString(),
                            Value = rule.Value
                        }).ToList()
                    }
            },
            Parameters = operation.Parameters.Select(parameter => new ParameterDto
            {
                Source = parameter.Source.Name,
                Target = parameter.Target.Name,
                SourceFromType = parameter.SourceFromType
            }).ToList()
        };
    }

    private static TransferOperation ToOperation(OperationDto dto)
    {
        var mode = ParseEnum<TransferMode>(dto.Mode);
        return new TransferOperation(
            dto.Name ?? string.Empty,
            mode,
            ToScope(dto),
            ToParameters(dto, mode));
    }

    private static IReadOnlyList<TransferParameter> ToParameters(OperationDto dto, TransferMode mode)
    {
        if (dto.Parameters is { Count: > 0 })
            return dto.Parameters
                .Select(parameter => new TransferParameter(
                    new ParameterRef(parameter.Source ?? string.Empty),
                    new ParameterRef(parameter.Target ?? string.Empty),
                    parameter.SourceFromType))
                .ToList();

        // Legacy single-parameter payload (SourceParameter/TargetParameter).
        var source = dto.SourceParameter ?? string.Empty;
        var target = mode == TransferMode.HostToNested ? source : dto.TargetParameter ?? source;
        return new[] { new TransferParameter(new ParameterRef(source), new ParameterRef(target)) };
    }

    private static ElementScope ToScope(OperationDto dto)
    {
        var kind = ParseEnum<ScopeKind>(dto.Scope?.Kind);
        if (kind != ScopeKind.ByFilter) return new ElementScope(kind);

        if (dto.Scope?.Filter is { } filter)
            return new ElementScope(kind, new ElementFilterDefinition(
                filter.Categories ?? new List<string>(),
                (filter.Rules ?? new List<RuleDto>())
                    .Select(rule => new ElementFilterRule(
                        rule.ParameterName ?? string.Empty,
                        ParseEnum<ElementFilterOperator>(rule.Operator),
                        rule.Value ?? string.Empty))
                    .ToList()));

        // Legacy named-filter payload: an empty definition imposes no restriction.
        return new ElementScope(kind, ElementFilterDefinition.Empty);
    }

    private static T ParseEnum<T>(string? value) where T : struct, Enum
    {
        if (Enum.TryParse(value, true, out T result)) return result;
        throw new FormatException($"Unrecognized {typeof(T).Name}: '{value}'");
    }

    public sealed class OperationDto
    {
        public string? Name { get; set; }
        public string? Mode { get; set; }
        public ScopeDto? Scope { get; set; }
        public List<ParameterDto>? Parameters { get; set; }

        // Legacy single-parameter fields, kept for reading pre-redesign presets.
        public string? SourceParameter { get; set; }
        public string? TargetParameter { get; set; }
    }

    /// <summary>
    ///     One parameter pair of a preset. <see cref="SourceFromType" /> is absent from presets saved
    ///     before the flag existed; <see cref="DataContractJsonSerializer" /> then leaves it
    ///     <see langword="false" />, which matches the old instance-first behavior.
    /// </summary>
    public sealed class ParameterDto
    {
        public string? Source { get; set; }
        public string? Target { get; set; }

        /// <summary>Whether the source value is read from the element type only, once per type.</summary>
        public bool SourceFromType { get; set; }
    }

    public sealed class ScopeDto
    {
        public string? Kind { get; set; }
        public FilterDto? Filter { get; set; }
    }

    public sealed class FilterDto
    {
        public List<string>? Categories { get; set; }
        public List<RuleDto>? Rules { get; set; }
    }

    public sealed class RuleDto
    {
        public string? ParameterName { get; set; }
        public string? Operator { get; set; }
        public string? Value { get; set; }
    }
}
