using System;

namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     A single parameter transfer: the source parameter the value is read from and the target
///     parameter it is written to. In <see cref="TransferMode.HostToNested" /> the two names are equal.
/// </summary>
public sealed class TransferParameter
{
    public TransferParameter(ParameterRef source, ParameterRef target, bool sourceFromType = false)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
        Target = target ?? throw new ArgumentNullException(nameof(target));
        SourceFromType = sourceFromType;
    }

    public ParameterRef Source { get; }

    public ParameterRef Target { get; }

    /// <summary>
    ///     Whether the source value is read from the element type only, once per type, instead of
    ///     from the instance (with a fallback to its type).
    /// </summary>
    public bool SourceFromType { get; }
}
