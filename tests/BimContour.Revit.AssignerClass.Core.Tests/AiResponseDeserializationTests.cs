using System.Net;
using System.Text.Json;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Serialization;
using BimContour.Revit.AssignerClass.Core.Tests.TestDoubles;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class AiResponseDeserializationTests
{
    /// <summary>A real DeepSeek/OpenAI-shaped response with choices and usage.</summary>
    private const string RealResponseJson = """
        {
          "id": "b1f2c3d4-0000-4000-8000-123456789abc",
          "object": "chat.completion",
          "created": 1729000000,
          "model": "deepseek-flash",
          "choices": [
            {
              "index": 0,
              "message": {
                "role": "assistant",
                "content": "[{\"elementId\": 321, \"code\": \"21.02.01\"}, {\"elementId\": 322, \"code\": \"30.01.01\"}]"
              },
              "logprobs": null,
              "finish_reason": "stop"
            }
          ],
          "usage": {
            "prompt_tokens": 512,
            "completion_tokens": 34,
            "total_tokens": 546,
            "prompt_cache_hit_tokens": 0,
            "prompt_cache_miss_tokens": 512
          },
          "system_fingerprint": "fp_abc123"
        }
        """;

    /// <summary>The same contract with a markdown fence inside the completion content.</summary>
    private const string FencedResponseJson = """
        {
          "choices": [
            {
              "message": {
                "role": "assistant",
                "content": "```json\n[{\"elementId\": 7, \"code\": \"30.01.01\"}]\n```"
              }
            }
          ],
          "usage": { "prompt_tokens": 10, "completion_tokens": 5 }
        }
        """;

    [Test]
    public async Task SharedOptions_DeserializeDeepSeekResponse()
    {
        var response = JsonSerializer.Deserialize<AiResponse>(RealResponseJson, AssignerJson.Options);

        await Assert.That(response).IsNotNull();
        await Assert.That(response!.Choices.Count).IsEqualTo(1);
        await Assert.That(response.Choices[0].Message.Content).Contains("\"elementId\": 321");
        await Assert.That(response.Usage).IsNotNull();
        await Assert.That(response.Usage!.PromptTokens).IsEqualTo(512);
        await Assert.That(response.Usage.CompletionTokens).IsEqualTo(34);
        await Assert.That(response.Usage.PromptCacheHitTokens).IsEqualTo(0);
        await Assert.That(response.Usage.PromptCacheMissTokens).IsEqualTo(512);
    }

    [Test]
    public async Task PublicClient_DeserializesDeepSeekResponseAndExtractsContent()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(RealResponseJson);
        var client = CreateClient(handler);

        var response = await client.CompleteAsync(Request(), CancellationToken.None);

        await Assert.That(response.Choices.Count).IsEqualTo(1);
        await Assert.That(response.Choices[0].Message.Role).IsEqualTo("assistant");
        await Assert.That(response.Choices[0].Message.Content).Contains("\"elementId\": 321");
        await Assert.That(response.Usage!.PromptTokens).IsEqualTo(512);
    }

    [Test]
    public async Task ClientContent_WithMarkdownFence_IsParsed()
    {
        var handler = new StubHttpMessageHandler().EnqueueJson(FencedResponseJson);
        var client = CreateClient(handler);

        var response = await client.CompleteAsync(Request(), CancellationToken.None);
        var assignments = AiResponseParser.Parse(
            response.Choices[0].Message.Content, new HashSet<string> { "30.01.01" });

        await Assert.That(assignments).IsNotNull();
        await Assert.That(assignments!.Count).IsEqualTo(1);
        await Assert.That(assignments[0].ElementId).IsEqualTo(7);
        await Assert.That(assignments[0].Code).IsEqualTo("30.01.01");
    }

    private static OpenAiCompatibleClient CreateClient(StubHttpMessageHandler handler)
    {
        return new OpenAiCompatibleClient(
            new HttpClient(handler), "https://api.deepseek.com/v1", "secret-key", "deepseek-flash", 10);
    }

    private static AiRequest Request()
    {
        return new AiRequest("deepseek-flash", [new AiMessage("user", "assign")], 0);
    }
}
