using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.ParameterManager.Services;

/// <summary>
///     Resolves the source type parameter once per element type and caches it with its formatted
///     value. A type parameter is shared by all instances of the type, so reading it per instance
///     would only repeat the same lookup.
/// </summary>
internal sealed class SourceTypeParameterCache
{
    private readonly Document _document;
    private readonly Dictionary<long, Entry> _entries = new();

    public SourceTypeParameterCache(Document document) => _document = document;

    /// <summary>
    ///     Gets the source type parameter and its formatted value for the element's type, or
    ///     <see langword="null" /> when the element has no type or the type lacks the parameter.
    /// </summary>
    public (Parameter Parameter, string Value)? Get(Element source, string parameterName)
    {
        var typeId = source.GetTypeId();
        if (typeId == ElementId.InvalidElementId) return null;

        var key = typeId.ToLong();
        if (!_entries.TryGetValue(key, out var entry))
        {
            var parameter = typeId.ToElement<Element>(_document)?.FindParameter(parameterName);
            entry = new Entry(parameter, parameter is null ? null : ParameterValueTransfer.FormatValue(parameter));
            _entries.Add(key, entry);
        }

        return entry.Parameter is null ? null : (entry.Parameter, entry.Value ?? string.Empty);
    }

    private readonly struct Entry
    {
        public Entry(Parameter? parameter, string? value)
        {
            Parameter = parameter;
            Value = value;
        }

        public Parameter? Parameter { get; }

        public string? Value { get; }
    }
}
