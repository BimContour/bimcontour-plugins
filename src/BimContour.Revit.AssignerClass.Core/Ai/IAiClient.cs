using System.Threading;
using System.Threading.Tasks;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>The transport of the assignment pipeline: one chat completion call and a connection probe.</summary>
public interface IAiClient
{
    /// <summary>Sends the request and returns the provider response.</summary>
    Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken cancellationToken);

    /// <summary>
    ///     Checks whether the provider answers its models endpoint; transport and protocol failures
    ///     yield <see langword="false" />, while caller cancellation propagates.
    /// </summary>
    Task<bool> IsReachableAsync(CancellationToken cancellationToken);
}
