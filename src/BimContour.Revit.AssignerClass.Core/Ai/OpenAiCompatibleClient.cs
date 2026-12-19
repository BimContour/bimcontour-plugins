using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     The HTTP transport of an OpenAI-compatible provider. The client posts to
///     <c>{baseUrl}/chat/completions</c>, retries transient transport failures, HTTP 429 and 5xx
///     responses, and probes the connection with <c>GET {baseUrl}/models</c>. The per-request timeout
///     is applied through a linked cancellation token, so the caller's <see cref="HttpClient" /> is
///     never reconfigured. The API key never appears in exception messages; the first 500 characters
///     of the provider body do, to make a rejected request diagnosable. The retry outcome and the
///     failure builders live in <c>OpenAiCompatibleClient.Outcomes.cs</c>.
/// </summary>
public sealed partial class OpenAiCompatibleClient : IAiClient
{
    private const int BodySnippetLength = 500;
    private const int TooManyRequestsStatus = 429;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _modelName;
    private readonly int _retries;
    private readonly TimeSpan _timeout;
    private readonly string _chatCompletionsUrl;
    private readonly string _modelsUrl;

    public OpenAiCompatibleClient(
        HttpClient httpClient,
        string baseUrl,
        string apiKey,
        string model,
        int timeoutSeconds,
        int retries = 2)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _apiKey = apiKey ?? throw new ArgumentNullException(nameof(apiKey));
        _modelName = model ?? throw new ArgumentNullException(nameof(model));
        _retries = Math.Max(0, retries);
        _timeout = timeoutSeconds > 0 ? TimeSpan.FromSeconds(timeoutSeconds) : Timeout.InfiniteTimeSpan;

        var normalized = NormalizeBaseUrl(baseUrl);
        _chatCompletionsUrl = normalized + "/chat/completions";
        _modelsUrl = normalized + "/models";
    }

    /// <inheritdoc />
    public async Task<AiResponse> CompleteAsync(AiRequest request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var model = string.IsNullOrWhiteSpace(request.Model) ? _modelName : request.Model;
        var body = AssignerJson.Serialize(new AiRequest(model, request.Messages, request.Temperature));

        var attempts = _retries + 1;
        HttpStatusCode? lastStatus = null;
        string? lastBodySnippet = null;
        Exception? lastError = null;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var outcome = await AttemptAsync(body, cancellationToken).ConfigureAwait(false);
            if (outcome.Response is not null) return outcome.Response;

            // A non-retryable status or an unreadable payload fails the call on the first attempt.
            if (outcome.Failure is not null) throw outcome.Failure;

            lastStatus = outcome.Status;
            lastBodySnippet = outcome.BodySnippet;
            lastError = outcome.Error;

            if (attempt < attempts) await Task.Delay(RetryDelay, cancellationToken).ConfigureAwait(false);
        }

        throw CreateFailure(attempts, lastStatus, lastBodySnippet, lastError);
    }

    /// <inheritdoc />
    public async Task<bool> IsReachableAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_timeout != Timeout.InfiniteTimeSpan) timeoutSource.CancelAfter(_timeout);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _modelsUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

            using var response = await _httpClient.SendAsync(request, timeoutSource.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Caller cancellation is not a reachability verdict.
            throw;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task<AttemptOutcome> AttemptAsync(string body, CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_timeout != Timeout.InfiniteTimeSpan) timeoutSource.CancelAfter(_timeout);

        try
        {
            using var response = await SendAsync(body, timeoutSource.Token).ConfigureAwait(false);
            var responseBody = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            return Interpret(response, responseBody);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException exception)
        {
            // The per-request timeout fired rather than the caller: retry as a transport failure.
            return AttemptOutcome.FromError(exception);
        }
        catch (Exception exception) when (IsTransient(exception))
        {
            return AttemptOutcome.FromError(exception);
        }
        catch (Exception exception)
        {
            // A broken base URL or an invalid header value fails identically on every attempt:
            // report it as a client failure and let CompleteAsync stop without a retry.
            return AttemptOutcome.FromFailure(CreateUnexpectedFailure(exception));
        }
    }

    private async Task<HttpResponseMessage> SendAsync(string body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _chatCompletionsUrl)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

        return await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static AttemptOutcome Interpret(HttpResponseMessage response, string responseBody)
    {
        var snippet = Snippet(responseBody);

        if (!response.IsSuccessStatusCode)
        {
            return IsRetryableStatus(response.StatusCode)
                ? AttemptOutcome.FromStatus(response.StatusCode, snippet)
                : AttemptOutcome.FromFailure(CreateStatusFailure(response.StatusCode, snippet));
        }

        try
        {
            var payload = JsonSerializer.Deserialize<AiResponse>(responseBody, AssignerJson.Options);

            return payload is null
                ? AttemptOutcome.FromFailure(CreateMalformedResponseFailure(snippet, null))
                : AttemptOutcome.FromResponse(payload);
        }
        catch (JsonException exception)
        {
            return AttemptOutcome.FromFailure(CreateMalformedResponseFailure(snippet, exception));
        }
    }

}
