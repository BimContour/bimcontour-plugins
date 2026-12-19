using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>The request body of an OpenAI-compatible <c>chat/completions</c> call.</summary>
public sealed class AiRequest
{
    public AiRequest(string model, IReadOnlyList<AiMessage> messages, double temperature)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        Messages = messages ?? throw new ArgumentNullException(nameof(messages));
        Temperature = temperature;
    }

    [JsonPropertyName("model")]
    public string Model { get; }

    [JsonPropertyName("messages")]
    public IReadOnlyList<AiMessage> Messages { get; }

    [JsonPropertyName("temperature")]
    public double Temperature { get; }
}

/// <summary>One chat message of the OpenAI contract.</summary>
public sealed class AiMessage
{
    public AiMessage()
    {
    }

    public AiMessage(string role, string content)
    {
        Role = role ?? throw new ArgumentNullException(nameof(role));
        Content = content ?? throw new ArgumentNullException(nameof(content));
    }

    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;
}

/// <summary>The response body of an OpenAI-compatible <c>chat/completions</c> call.</summary>
public sealed class AiResponse
{
    [JsonPropertyName("choices")]
    public IReadOnlyList<AiChoice> Choices { get; set; } = Array.Empty<AiChoice>();

    [JsonPropertyName("usage")]
    public AiUsage? Usage { get; set; }
}

/// <summary>One completion choice of the OpenAI contract.</summary>
public sealed class AiChoice
{
    [JsonPropertyName("message")]
    public AiMessage Message { get; set; } = new();
}

/// <summary>The token usage reported by the provider.</summary>
public sealed class AiUsage
{
    [JsonPropertyName("prompt_tokens")]
    public int PromptTokens { get; set; }

    [JsonPropertyName("completion_tokens")]
    public int CompletionTokens { get; set; }

    /// <summary>
    ///     The input tokens served from the provider's prompt cache (DeepSeek extension of the
    ///     OpenAI contract). The assignment pipeline sends the same system message on every batch,
    ///     so after the first batch the provider usually reports the whole prefix as a hit.
    /// </summary>
    [JsonPropertyName("prompt_cache_hit_tokens")]
    public int PromptCacheHitTokens { get; set; }

    /// <summary>The input tokens billed at the full (cache-miss) rate (DeepSeek extension).</summary>
    [JsonPropertyName("prompt_cache_miss_tokens")]
    public int PromptCacheMissTokens { get; set; }
}
