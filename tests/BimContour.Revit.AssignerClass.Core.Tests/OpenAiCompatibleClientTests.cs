using System.Net;
using System.Text.Json;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Tests.TestDoubles;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class OpenAiCompatibleClientTests
{
    private const string ChatResponseJson = """
        {
          "id": "chatcmpl-1",
          "object": "chat.completion",
          "created": 1710000000,
          "model": "deepseek-flash",
          "choices": [
            {
              "index": 0,
              "message": {
                "role": "assistant",
                "content": "[{\"elementId\": 101, \"code\": \"21.02.01\"}]"
              },
              "finish_reason": "stop"
            }
          ],
          "usage": { "prompt_tokens": 120, "completion_tokens": 18, "total_tokens": 138 }
        }
        """;

    [Test]
    public async Task CompleteAsync_WithoutTrailingSlash_PostsToChatCompletions()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1");

        await client.CompleteAsync(Request(), CancellationToken.None);

        await Assert.That(handler.Urls[0]).IsEqualTo("https://api.example.com/v1/chat/completions");
        await Assert.That(handler.Methods[0]).IsEqualTo(HttpMethod.Post);
    }

    [Test]
    public async Task CompleteAsync_WithTrailingSlash_DoesNotDoubleSlash()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1/");

        await client.CompleteAsync(Request(), CancellationToken.None);

        await Assert.That(handler.Urls[0]).IsEqualTo("https://api.example.com/v1/chat/completions");
    }

    [Test]
    public async Task CompleteAsync_SendsBearerAuthorization()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1");

        await client.CompleteAsync(Request(), CancellationToken.None);

        await Assert.That(handler.Authorizations[0]).IsEqualTo("Bearer secret-key");
    }

    [Test]
    public async Task CompleteAsync_RequestModelOverridesConfiguredModel()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1");

        await client.CompleteAsync(Request("other-model"), CancellationToken.None);

        using var document = JsonDocument.Parse(handler.Bodies[0]);
        await Assert.That(document.RootElement.GetProperty("model").GetString()).IsEqualTo("other-model");
        await Assert.That(document.RootElement.GetProperty("messages").GetArrayLength()).IsEqualTo(2);
        await Assert.That(document.RootElement.GetProperty("messages")[1].GetProperty("content").GetString())
            .Contains("elementId");
    }

    [Test]
    public async Task CompleteAsync_EmptyRequestModel_FallsBackToConfiguredModel()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1");

        await client.CompleteAsync(Request("  "), CancellationToken.None);

        using var document = JsonDocument.Parse(handler.Bodies[0]);
        await Assert.That(document.RootElement.GetProperty("model").GetString()).IsEqualTo("deepseek-flash");
    }

    [Test]
    public async Task Constructor_DoesNotChangeHttpClientTimeout()
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler())
        {
            Timeout = TimeSpan.FromSeconds(7)
        };

        _ = new OpenAiCompatibleClient(
            httpClient, "https://api.example.com/v1", "secret-key", "deepseek-flash", timeoutSeconds: 10);

        await Assert.That(httpClient.Timeout).IsEqualTo(TimeSpan.FromSeconds(7));
    }

    [Test]
    public async Task CompleteAsync_ClientError_DoesNotRetryAndIncludesBodySnippet()
    {
        var handler = new StubHttpMessageHandler().EnqueueStatus(
            HttpStatusCode.BadRequest, """{"error":"model not found"}""");
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 2);

        var exception = await CaptureAiClientException(
            async () => await client.CompleteAsync(Request(), CancellationToken.None));

        await Assert.That(handler.CallCount).IsEqualTo(1);
        await Assert.That(exception.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(exception.Message).Contains("model not found");
        await Assert.That(exception.Message).DoesNotContain("secret-key");
    }

    [Test]
    public async Task CompleteAsync_TooManyRequests_IsRetried()
    {
        var handler = new StubHttpMessageHandler()
            .EnqueueStatus((HttpStatusCode)429, "slow down")
            .EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 1);

        var response = await client.CompleteAsync(Request(), CancellationToken.None);

        await Assert.That(handler.CallCount).IsEqualTo(2);
        await Assert.That(response.Choices.Count).IsEqualTo(1);
    }

    [Test]
    public async Task CompleteAsync_ExhaustedServerError_IncludesBodySnippet()
    {
        var handler = new StubHttpMessageHandler().EnqueueStatus(
            HttpStatusCode.InternalServerError, """{"error":"provider exploded"}""");
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 0);

        var exception = await CaptureAiClientException(
            async () => await client.CompleteAsync(Request(), CancellationToken.None));

        await Assert.That(exception.Message).Contains("provider exploded");
        await Assert.That(exception.Message).Contains("HTTP 500");
    }

    [Test]
    public async Task CompleteAsync_LongProviderBody_IsSnippetTruncated()
    {
        var body = new string('e', 1000);
        var handler = new StubHttpMessageHandler().EnqueueStatus(HttpStatusCode.BadRequest, body);
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 0);

        var exception = await CaptureAiClientException(
            async () => await client.CompleteAsync(Request(), CancellationToken.None));

        await Assert.That(exception.Message).Contains(new string('e', 500));
        await Assert.That(exception.Message).DoesNotContain(new string('e', 501));
    }

    [Test]
    public async Task CompleteAsync_PerRequestTimeout_FiresWithoutTouchingHttpClient()
    {
        var handler = new StubHttpMessageHandler().EnqueueDelay(TimeSpan.FromSeconds(5));
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 0, timeoutSeconds: 1);

        var exception = await CaptureAiClientException(
            async () => await client.CompleteAsync(Request(), CancellationToken.None));

        await Assert.That(handler.CallCount).IsEqualTo(1);
        await Assert.That(exception.StatusCode).IsNull();
    }

    [Test]
    public async Task CompleteAsync_MalformedResponse_ThrowsAiClientExceptionWithoutRetry()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson("not json at all");
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 2);

        var exception = await CaptureAiClientException(
            async () => await client.CompleteAsync(Request(), CancellationToken.None));

        await Assert.That(handler.CallCount).IsEqualTo(1);
        await Assert.That(exception.Message).Contains("not json at all");
    }

    [Test]
    public async Task CompleteAsync_ValidJson_ReturnsDeserializedResponse()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1");

        var response = await client.CompleteAsync(Request(), CancellationToken.None);

        await Assert.That(response.Choices.Count).IsEqualTo(1);
        await Assert.That(response.Choices[0].Message.Role).IsEqualTo("assistant");
        await Assert.That(response.Choices[0].Message.Content)
            .IsEqualTo("[{\"elementId\": 101, \"code\": \"21.02.01\"}]");
        await Assert.That(response.Usage).IsNotNull();
        await Assert.That(response.Usage!.PromptTokens).IsEqualTo(120);
        await Assert.That(response.Usage.CompletionTokens).IsEqualTo(18);
    }

    [Test]
    public async Task CompleteAsync_ServerErrorThenSuccess_RetriesAndSucceeds()
    {
        var handler = new StubHttpMessageHandler()
            .EnqueueStatus(HttpStatusCode.InternalServerError)
            .EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 2);

        var response = await client.CompleteAsync(Request(), CancellationToken.None);

        await Assert.That(handler.CallCount).IsEqualTo(2);
        await Assert.That(response.Choices.Count).IsEqualTo(1);
    }

    [Test]
    public async Task CompleteAsync_ServerErrorAlways_ThrowsAiClientException()
    {
        var handler = new StubHttpMessageHandler().EnqueueStatus(HttpStatusCode.InternalServerError);
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 0);

        var exception = await CaptureAiClientException(
            async () => await client.CompleteAsync(Request(), CancellationToken.None));

        await Assert.That(exception.StatusCode).IsEqualTo(HttpStatusCode.InternalServerError);
        await Assert.That(exception.Message).Contains("HTTP 500");
        await Assert.That(exception.Message).DoesNotContain("secret-key");
        await Assert.That(handler.CallCount).IsEqualTo(1);
    }

    [Test]
    public async Task CompleteAsync_TransportExceptionThenSuccess_RetriesAndSucceeds()
    {
        var handler = new StubHttpMessageHandler()
            .EnqueueException(new HttpRequestException("connection refused"))
            .EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 1);

        var response = await client.CompleteAsync(Request(), CancellationToken.None);

        await Assert.That(handler.CallCount).IsEqualTo(2);
        await Assert.That(response.Choices.Count).IsEqualTo(1);
    }

    [Test]
    public async Task CompleteAsync_CancelledToken_ThrowsWithoutCall()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "https://api.example.com/v1");
        using var source = new CancellationTokenSource();
        source.Cancel();

        await CaptureCancellation(async () => await client.CompleteAsync(Request(), source.Token));

        await Assert.That(handler.CallCount).IsEqualTo(0);
    }

    [Test]
    public async Task CompleteAsync_CallerCancellationDuringSend_PropagatesOperationCanceled()
    {
        var handler = new StubHttpMessageHandler().EnqueueDelay(TimeSpan.FromSeconds(5));
        var client = CreateClient(handler, "https://api.example.com/v1", retries: 2, timeoutSeconds: 30);
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await CaptureCancellation(async () => await client.CompleteAsync(Request(), source.Token));

        await Assert.That(handler.CallCount).IsEqualTo(1);
    }

    [Test]
    public async Task CompleteAsync_InvalidBaseUrl_ThrowsAiClientExceptionWithoutRetry()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(ChatResponseJson);
        var client = CreateClient(handler, "not a valid url", retries: 2);

        var exception = await CaptureAiClientException(
            async () => await client.CompleteAsync(Request(), CancellationToken.None));

        await Assert.That(exception.StatusCode).IsNull();
        await Assert.That(exception.Message).Contains("AI provider request failed");
        await Assert.That(handler.CallCount).IsEqualTo(0);
    }

    [Test]
    public async Task CompleteAsync_InvalidApiKey_ThrowsAiClientExceptionWithoutEchoingTheKey()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(ChatResponseJson);
        var client = new OpenAiCompatibleClient(
            new HttpClient(handler), "https://api.example.com/v1", "secret\nkey", "deepseek-flash",
            timeoutSeconds: 10, retries: 2);

        var exception = await CaptureAiClientException(
            async () => await client.CompleteAsync(Request(), CancellationToken.None));

        await Assert.That(exception.Message).DoesNotContain("secret");
        await Assert.That(handler.CallCount).IsEqualTo(0);
    }

    [Test]
    public async Task IsReachableAsync_OkResponse_ReturnsTrue()
    {
        var handler = new StubHttpMessageHandler().EnqueueStatus(HttpStatusCode.OK);
        var client = CreateClient(handler, "https://api.example.com/v1");

        var reachable = await client.IsReachableAsync(CancellationToken.None);

        await Assert.That(reachable).IsTrue();
        await Assert.That(handler.Urls[0]).IsEqualTo("https://api.example.com/v1/models");
        await Assert.That(handler.Methods[0]).IsEqualTo(HttpMethod.Get);
        await Assert.That(handler.Authorizations[0]).IsEqualTo("Bearer secret-key");
    }

    [Test]
    public async Task IsReachableAsync_NonSuccess_ReturnsFalse()
    {
        var handler = new StubHttpMessageHandler().EnqueueStatus(HttpStatusCode.Unauthorized);
        var client = CreateClient(handler, "https://api.example.com/v1");

        await Assert.That(await client.IsReachableAsync(CancellationToken.None)).IsFalse();
    }

    [Test]
    public async Task IsReachableAsync_Exception_ReturnsFalse()
    {
        var handler = new StubHttpMessageHandler().EnqueueException(new HttpRequestException("offline"));
        var client = CreateClient(handler, "https://api.example.com/v1");

        await Assert.That(await client.IsReachableAsync(CancellationToken.None)).IsFalse();
    }

    [Test]
    public async Task IsReachableAsync_CancelledToken_ThrowsOperationCanceled()
    {
        var handler = new StubHttpMessageHandler().EnqueueStatus(HttpStatusCode.OK);
        var client = CreateClient(handler, "https://api.example.com/v1");
        using var source = new CancellationTokenSource();
        source.Cancel();

        await CaptureCancellation(async () => await client.IsReachableAsync(source.Token));

        await Assert.That(handler.CallCount).IsEqualTo(0);
    }

    private static OpenAiCompatibleClient CreateClient(
        StubHttpMessageHandler handler,
        string baseUrl,
        int retries = 2,
        int timeoutSeconds = 10)
    {
        return new OpenAiCompatibleClient(
            new HttpClient(handler), baseUrl, "secret-key", "deepseek-flash",
            timeoutSeconds: timeoutSeconds, retries: retries);
    }

    private static AiRequest Request(string model = "deepseek-flash")
    {
        return new AiRequest(
            model,
            [new AiMessage("system", "system text"), new AiMessage("user", "{\"elementId\":1}")],
            0);
    }

    private static async Task<AiClientException> CaptureAiClientException(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (AiClientException exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Expected AiClientException");
    }

    private static async Task CaptureCancellation(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            return;
        }

        throw new InvalidOperationException("Expected OperationCanceledException");
    }
}
