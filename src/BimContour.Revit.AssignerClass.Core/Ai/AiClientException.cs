using System;
using System.Net;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     The failure of an AI provider call after all retries are exhausted. The message never
///     contains the API key.
/// </summary>
public sealed class AiClientException : Exception
{
    public AiClientException(string message, HttpStatusCode? statusCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }

    /// <summary>The HTTP status of the last attempt, or <see langword="null" /> when the call failed before a response.</summary>
    public HttpStatusCode? StatusCode { get; }
}
