using System.Net;
using System.Text;

namespace BimContour.Revit.AssignerClass.Core.Tests.TestDoubles;

/// <summary>An HTTP handler that replays queued responses and records every request.</summary>
internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<CancellationToken, Task<HttpResponseMessage>>> responses = new();

    public List<string> Urls { get; } = new();

    public List<HttpMethod> Methods { get; } = new();

    public List<string?> Authorizations { get; } = new();

    public List<string> Bodies { get; } = new();

    public int CallCount => Urls.Count;

    public StubHttpMessageHandler EnqueueJson(string json)
    {
        return Enqueue(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        }));
    }

    public StubHttpMessageHandler EnqueueStatus(HttpStatusCode status, string body = "")
    {
        return Enqueue(_ => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        }));
    }

    public StubHttpMessageHandler EnqueueException(Exception exception)
    {
        return Enqueue(_ => Task.FromException<HttpResponseMessage>(exception));
    }

    /// <summary>Answers only after the delay; the request cancellation token aborts the wait.</summary>
    public StubHttpMessageHandler EnqueueDelay(TimeSpan delay)
    {
        return Enqueue(async cancellationToken =>
        {
            await Task.Delay(delay, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Urls.Add(request.RequestUri!.ToString());
        Methods.Add(request.Method);
        Authorizations.Add(request.Headers.Authorization?.ToString());
        Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync());

        if (responses.Count == 0) throw new InvalidOperationException("No stubbed response");

        return await responses.Dequeue()(cancellationToken);
    }

    private StubHttpMessageHandler Enqueue(Func<CancellationToken, Task<HttpResponseMessage>> response)
    {
        responses.Enqueue(response);
        return this;
    }
}
