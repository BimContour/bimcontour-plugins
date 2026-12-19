using System;

namespace BimContour.Revit.FilterAssigner.Core.Definitions;

/// <summary>
///     One value assignment: the target parameter, the constant value written to it, and whether the
///     value goes to the element instance or to its type.
/// </summary>
public sealed class AssignmentRule
{
    public AssignmentRule(
        string targetParameterName,
        string constantValue,
        TargetKind targetKind = TargetKind.Instance)
    {
        TargetParameterName = string.IsNullOrWhiteSpace(targetParameterName)
            ? throw new ArgumentException("Target parameter name is required", nameof(targetParameterName))
            : targetParameterName;
        ConstantValue = string.IsNullOrWhiteSpace(constantValue)
            ? throw new ArgumentException("Constant value is required", nameof(constantValue))
            : constantValue;
        TargetKind = targetKind;
    }

    /// <summary>The name of the parameter that receives the value.</summary>
    public string TargetParameterName { get; }

    /// <summary>The constant value to write; never empty.</summary>
    public string ConstantValue { get; }

    /// <summary>Whether the value is written to the instance or to the type.</summary>
    public TargetKind TargetKind { get; }

    /// <summary>Creates an independent copy of the rule.</summary>
    public AssignmentRule Clone()
    {
        return new AssignmentRule(TargetParameterName, ConstantValue, TargetKind);
    }
}
