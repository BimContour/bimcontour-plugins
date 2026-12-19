using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     The provider half of the assignment pipeline: builds the client, calls the batched AI
///     service and hands its outcome — complete or stopped by the user — back to the run.
/// </summary>
public sealed partial class AssignmentPipelineService
{
    private async Task<(AiAssignmentOutcome? Outcome, string? Error)>
        RequestAssignmentsAsync(
            IReadOnlyList<ElementDescriptor> unitDescriptors,
            IReadOnlyList<ClassifierPosition> positions,
            string? projectContext,
            string contextVersion,
            AppSettings settings,
            int batchSize,
            int concurrency,
            CancellationToken cancellationToken)
    {
        // The run owns the transport, so its connection pool is released as soon as the run ends.
        using var http = AiClientFactory.CreateHttpClient();
        var client = CreateClient(http, settings);

        // The one place that marshals progress onto the UI thread; the view model consumes the
        // event directly.
        var progress = new Progress<AiProgress>(value =>
            InvokeOnUiThread(() => Progress?.Invoke(value)));

        try
        {
            var service = new AiAssignmentService(client, _cache, progress);

            // batchSize is the run's effective size: the configured one or the whole selection in
            // the small-model single-request mode. A stopped run returns the assignments of the
            // finished batches instead of throwing; only a provider failure is an error.
            var outcome = await service.AssignAsync(
                    unitDescriptors, positions, projectContext, contextVersion,
                    settings.AiModel, batchSize, concurrency, cancellationToken)
                .ConfigureAwait(false);

            return (outcome, null);
        }
        catch (AiClientException exception)
        {
            // Only the message is logged: the inner exception of a transport failure may carry the
            // request headers, and the API key must never reach the log.
            _logger.LogError("AssignerClass: прогон ИИ завершился ошибкой: {Message}", exception.Message);
            return (null, "Ошибка ИИ: " + exception.Message);
        }
    }

    private static IAiClient CreateClient(HttpClient http, AppSettings settings) =>
        AiClientFactory.Create(
            http,
            settings.AiBaseUrl,
            settings.AiApiKey ?? string.Empty,
            settings.AiModel,
            settings.RequestTimeoutSeconds);
}
