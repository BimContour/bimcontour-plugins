using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     The retry outcome and the failure builders of <see cref="OpenAiCompatibleClient" />. Kept in
///     a separate file so the transport itself stays readable.
/// </summary>
public sealed partial class OpenAiCompatibleClient
{
    private static AiClientException CreateFailure(
        int attempts,
        HttpStatusCode? status,
        string? bodySnippet,
        Exception? error)
    {
        var builder = new StringBuilder("AI provider request failed after ")
            .Append(attempts.ToString(CultureInfo.InvariantCulture))
            .Append(attempts == 1 ? " attempt" : " attempts");

        if (status is not null)
        {
            AppendStatus(builder, status.Value);

            if (!string.IsNullOrEmpty(bodySnippet)) builder.Append(": ").Append(bodySnippet);
        }

        if (error is not null) builder.Append(": ").Append(error.Message);

        return new AiClientException(builder.ToString(), status, error);
    }

    private static AiClientException CreateStatusFailure(HttpStatusCode status, string bodySnippet)
    {
        var builder = new StringBuilder("AI provider request failed: ");
        AppendStatus(builder, status);

        if (bodySnippet.Length > 0) builder.Append(": ").Append(bodySnippet);

        return new AiClientException(builder.ToString(), status);
    }

    private static AiClientException CreateUnexpectedFailure(Exception exception)
    {
        // The raw message of a header-format failure can echo the API key, so only the type name
        // reaches the message; the exception itself stays available as the inner exception.
        return new AiClientException(
            $"AI provider request failed: {exception.GetType().Name}", null, exception);
    }

    private static AiClientException CreateMalformedResponseFailure(string bodySnippet, Exception? innerException)
    {
        var message = "AI provider returned a malformed response";

        if (bodySnippet.Length > 0) message += ": " + bodySnippet;

        return new AiClientException(message, null, innerException);
    }

    private static void AppendStatus(StringBuilder builder, HttpStatusCode status)
    {
        builder.Append("HTTP ")
            .Append(((int)status).ToString(CultureInfo.InvariantCulture))
            .Append(' ')
            .Append(status);
    }

    private static string Snippet(string body)
    {
        if (string.IsNullOrEmpty(body)) return string.Empty;

        var trimmed = body.Trim();

        return trimmed.Length <= BodySnippetLength
            ? trimmed
            : trimmed.Substring(0, BodySnippetLength) + "...";
    }

    private static string NormalizeBaseUrl(string baseUrl)
    {
        if (baseUrl is null) throw new ArgumentNullException(nameof(baseUrl));

        var normalized = baseUrl.Trim().TrimEnd('/');
        if (normalized.Length == 0) throw new ArgumentException("Base URL is empty", nameof(baseUrl));

        return normalized;
    }

    private static bool IsRetryableStatus(HttpStatusCode status)
    {
        return (int)status == TooManyRequestsStatus || (int)status >= 500;
    }

    private static bool IsTransient(Exception exception)
    {
        return exception is HttpRequestException || exception is IOException;
    }

    private sealed class AttemptOutcome
    {
        private AttemptOutcome(
            AiResponse? response,
            HttpStatusCode? status,
            string bodySnippet,
            Exception? error,
            AiClientException? failure)
        {
            Response = response;
            Status = status;
            BodySnippet = bodySnippet;
            Error = error;
            Failure = failure;
        }

        public AiResponse? Response { get; }

        public HttpStatusCode? Status { get; }

        public string BodySnippet { get; }

        public Exception? Error { get; }

        public AiClientException? Failure { get; }

        public static AttemptOutcome FromResponse(AiResponse response)
        {
            return new AttemptOutcome(response, null, string.Empty, null, null);
        }

        public static AttemptOutcome FromStatus(HttpStatusCode status, string bodySnippet)
        {
            return new AttemptOutcome(null, status, bodySnippet, null, null);
        }

        public static AttemptOutcome FromError(Exception error)
        {
            return new AttemptOutcome(null, null, string.Empty, error, null);
        }

        public static AttemptOutcome FromFailure(AiClientException failure)
        {
            return new AttemptOutcome(null, failure.StatusCode, string.Empty, null, failure);
        }
    }
}
