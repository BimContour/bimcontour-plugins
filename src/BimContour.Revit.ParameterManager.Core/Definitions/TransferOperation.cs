using System;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     A single value-transfer operation: a mode, a single element scope, and the parameters to copy.
///     This is the unit a preset stores. In <see cref="TransferMode.HostToNested" /> each parameter's
///     source and target are the same name (the value is copied from the host to each nested element).
/// </summary>
public sealed class TransferOperation
{
    public TransferOperation(
        string name,
        TransferMode mode,
        ElementScope scope,
        IReadOnlyList<TransferParameter> parameters)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Name is required", nameof(name)) : name;
        Mode = mode;
        Scope = scope ?? throw new ArgumentNullException(nameof(scope));
        Parameters = parameters ?? throw new ArgumentNullException(nameof(parameters));
        if (Parameters.Count == 0)
            throw new ArgumentException("At least one parameter is required", nameof(parameters));
    }

    public string Name { get; }

    public TransferMode Mode { get; }

    public ElementScope Scope { get; }

    public IReadOnlyList<TransferParameter> Parameters { get; }
}
