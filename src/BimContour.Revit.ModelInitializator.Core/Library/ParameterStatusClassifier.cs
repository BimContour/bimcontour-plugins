using System;
using System.Collections.Generic;
using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     Classifies each ФОП parameter by how it relates to the parameters already present in the
///     document. Names compare case-insensitively; data types compare as opaque type keys (the
///     <c>ForgeTypeId.TypeId</c> supplied by the Revit layer), so every type compares exactly.
/// </summary>
public sealed class ParameterStatusClassifier
{
    /// <summary>
    ///     Returns the presence of each definition. <paramref name="definitionTypeKeys" /> maps a ФОП
    ///     parameter's GUID to its type key; <paramref name="existingNameToTypeKey" /> maps an existing
    ///     parameter's name to its type key; <paramref name="duplicateNames" /> contains the names that are
    ///     bound more than once in the document.
    /// </summary>
    public IReadOnlyDictionary<Guid, ParameterPresence> Classify(
        IReadOnlyList<SharedParameterDefinition> definitions,
        IReadOnlyDictionary<Guid, string> definitionTypeKeys,
        IReadOnlyDictionary<string, string> existingNameToTypeKey,
        ISet<string> duplicateNames)
    {
        if (definitions is null) throw new ArgumentNullException(nameof(definitions));
        if (definitionTypeKeys is null) throw new ArgumentNullException(nameof(definitionTypeKeys));
        if (existingNameToTypeKey is null) throw new ArgumentNullException(nameof(existingNameToTypeKey));
        if (duplicateNames is null) throw new ArgumentNullException(nameof(duplicateNames));

        var result = new Dictionary<Guid, ParameterPresence>();
        foreach (var definition in definitions)
            result[definition.Guid] = ClassifyOne(definition, definitionTypeKeys, existingNameToTypeKey, duplicateNames);

        return result;
    }

    private static ParameterPresence ClassifyOne(
        SharedParameterDefinition definition,
        IReadOnlyDictionary<Guid, string> definitionTypeKeys,
        IReadOnlyDictionary<string, string> existing,
        ISet<string> duplicateNames)
    {
        if (duplicateNames.Contains(definition.Name))
            return ParameterPresence.Duplicate;

        foreach (var pair in existing)
        {
            if (!string.Equals(pair.Key, definition.Name, StringComparison.OrdinalIgnoreCase)) continue;

            var definitionType = definitionTypeKeys.TryGetValue(definition.Guid, out var key)
                ? key
                : definition.DataType;

            return string.Equals(definitionType, pair.Value, StringComparison.OrdinalIgnoreCase)
                ? ParameterPresence.FullyCorrect
                : ParameterPresence.PartiallyCorrect;
        }

        return ParameterPresence.Absent;
    }
}
