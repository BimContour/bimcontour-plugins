using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.Core.Pairing;

/// <summary>
///     Pure pairing rules over portable element ids. The host-to-nested mode needs Revit element
///     access and is therefore resolved by the Revit engine, not here.
/// </summary>
public static class Pairer
{
    /// <summary>
    ///     Pairs each source id with itself, for copying a parameter within the same element.
    /// </summary>
    public static IReadOnlyList<TransferPair> SameElements(IReadOnlyList<long> sourceIds)
    {
        if (sourceIds is null) throw new ArgumentNullException(nameof(sourceIds));
        return sourceIds.Select(id => new TransferPair(id, id)).ToList();
    }
}
