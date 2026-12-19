using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;
using BimContour.Revit.ParameterManager.Core.Pairing;

namespace BimContour.Revit.ParameterManager.Services;

/// <summary>
///     Builds the source/target element pairs of a transfer operation: same elements for
///     parameter-to-parameter, host with each nested element for host-to-nested.
/// </summary>
internal sealed class TransferPairBuilder
{
    private readonly ElementFilterCompiler _compiler;

    public TransferPairBuilder(ElementFilterCompiler compiler)
    {
        _compiler = compiler;
    }

    public IReadOnlyList<TransferPair> BuildPairs(Document document, TransferOperation operation)
    {
        var sourceIds = _compiler.Resolve(document, operation.Scope)
            .Select(element => element.Id.ToLong())
            .ToList();

        switch (operation.Mode)
        {
            case TransferMode.ParameterToParameter:
                return Pairer.SameElements(sourceIds);
            case TransferMode.HostToNested:
                return HostToNestedPairs(document, sourceIds);
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }
    }

    private static IReadOnlyList<TransferPair> HostToNestedPairs(Document document, IReadOnlyList<long> sourceIds)
    {
        var pairs = new List<TransferPair>();
        foreach (var sourceId in sourceIds)
        {
            // Revit 2022/2023 expose element ids as int32: an id above int32.MaxValue reads as a
            // negative long and ToElement would throw for it. The host cannot be resolved, so it
            // produces no pairs (an element without a host row is skipped silently).
            if (sourceId <= 0) continue;

            var host = sourceId.ToElementId().ToElement<Element>(document);
            if (host is null) continue;

            foreach (var nestedId in NestedElementIds(document, host))
                pairs.Add(new TransferPair(sourceId, nestedId.ToLong()));
        }

        return pairs;
    }

    /// <summary>
    ///     Nested elements one level down: family sub-components plus hosted family instances.
    /// </summary>
    private static IEnumerable<ElementId> NestedElementIds(Document document, Element host)
    {
        if (host is FamilyInstance familyInstance)
            foreach (var id in familyInstance.GetSubComponentIds())
                yield return id;

        foreach (var id in host.GetDependentElements(new ElementClassFilter(typeof(FamilyInstance))))
            yield return id;
    }
}
