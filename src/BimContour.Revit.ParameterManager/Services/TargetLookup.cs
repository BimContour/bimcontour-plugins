using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.Services;

/// <summary>The kind of a resolved target parameter.</summary>
internal enum TargetLookupKind
{
    Missing,
    Instance,
    Type
}

/// <summary>A resolved target parameter: absent, instance-bound, or type-bound with its type id.</summary>
internal readonly struct TargetLookup
{
    private TargetLookup(TargetLookupKind kind, Parameter? parameter, long typeId)
    {
        Kind = kind;
        Parameter = parameter;
        TypeId = typeId;
    }

    public TargetLookupKind Kind { get; }

    public Parameter? Parameter { get; }

    public long TypeId { get; }

    public static TargetLookup Missing => new(TargetLookupKind.Missing, null, 0L);

    public static TargetLookup Instance(Parameter parameter) => new(TargetLookupKind.Instance, parameter, 0L);

    public static TargetLookup Type(long typeId, Parameter parameter) => new(TargetLookupKind.Type, parameter, typeId);
}

/// <summary>
///     Accumulates the pairs sharing one target type together with the type's canonical parameter
///     handle, resolved once at classification time.
/// </summary>
internal sealed class TypeWriteGroup
{
    public TypeWriteGroup(Parameter typeParameter)
    {
        TypeParameter = typeParameter;
    }

    public Parameter TypeParameter { get; }

    public List<TransferPair> Pairs { get; } = new();
}
