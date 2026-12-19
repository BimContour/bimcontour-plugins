using System;
using System.Net.Http;
using System.Threading;
using BimContour.Revit.AssignerClass.Core.Ai;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Creates the AI HTTP transport. The per-request timeout is enforced by
///     <see cref="OpenAiCompatibleClient" /> through a linked cancellation token (or by the caller's
///     own token), so the <see cref="HttpClient" />'s built-in timeout must be disabled: otherwise
///     the default 100 s cap would silently cut any longer configured request timeout. The
///     connection probe and the assignment pipeline share this factory.
/// </summary>
public static class AiClientFactory
{
    /// <summary>Creates the HTTP client for AI calls with its built-in timeout disabled.</summary>
    public static HttpClient CreateHttpClient()
    {
        return new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>
    ///     Creates a client against <paramref name="baseUrl" /> over the caller's
    ///     <paramref name="httpClient" />, so the caller can dispose the transport together with the
    ///     operation that owns it.
    /// </summary>
    public static OpenAiCompatibleClient Create(
        HttpClient httpClient,
        string baseUrl,
        string apiKey,
        string model,
        int timeoutSeconds)
    {
        if (httpClient is null) throw new ArgumentNullException(nameof(httpClient));

        return new OpenAiCompatibleClient(httpClient, baseUrl, apiKey, model, timeoutSeconds);
    }

    /// <summary>
    ///     Creates a client against <paramref name="baseUrl" /> with a new transport. Pass
    ///     <c>timeoutSeconds: 0</c> when the caller owns the timeout (for example, a short-lived probe
    ///     with its own <see cref="CancellationTokenSource" />); the caller then also owns the
    ///     transport and should create it through <see cref="CreateHttpClient" /> instead.
    /// </summary>
    public static OpenAiCompatibleClient Create(string baseUrl, string apiKey, string model, int timeoutSeconds)
    {
        return Create(CreateHttpClient(), baseUrl, apiKey, model, timeoutSeconds);
    }
}
