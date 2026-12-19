using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Fills the empty position descriptions with AI-written text: splits the positions into
///     batches, asks the model for a description of every position of a batch, retries a batch once
///     when the response is unreadable, and reports progress after every batch. A batch that stays
///     unreadable is skipped, so the caller receives descriptions only for the covered positions.
/// </summary>
public sealed class PositionContextService
{
    private const double Temperature = 0;

    private readonly IAiClient _client;

    public PositionContextService(IAiClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>
    ///     Writes a description for every position. The result follows the order of
    ///     <paramref name="positions" /> and contains only positions the model described.
    /// </summary>
    public async Task<IReadOnlyList<(string Code, string Description)>> FillAsync(
        IReadOnlyList<ClassifierPosition> positions,
        string? projectContext,
        string model,
        int batchSize,
        IProgress<AiProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (positions is null) throw new ArgumentNullException(nameof(positions));
        if (model is null) throw new ArgumentNullException(nameof(model));
        if (positions.Count == 0) return Array.Empty<(string Code, string Description)>();

        var validCodes = new HashSet<string>(
            positions.Select(position => position.Code.Trim()), StringComparer.Ordinal);
        var systemMessage = BuildSystemMessage(positions, projectContext);
        var batches = BatchSplitter.Split(positions, batchSize);
        var descriptions = new Dictionary<string, string>(StringComparer.Ordinal);
        var processed = 0;

        for (var batchIndex = 0; batchIndex < batches.Count; batchIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var parsed = await RequestWithRetryAsync(
                    batches[batchIndex], systemMessage, validCodes, model, cancellationToken)
                .ConfigureAwait(false);

            if (parsed is not null)
            {
                foreach (var (code, description) in parsed)
                    descriptions[code] = description;
            }

            processed += batches[batchIndex].Count;
            progress?.Report(new AiProgress(batchIndex + 1, batches.Count, processed, positions.Count));
        }

        return CollectResult(positions, descriptions);
    }

    /// <summary>
    ///     Builds the system message: the expert role and the rules, the positions with their
    ///     titles in a marked data block, the optional project context, and the strict JSON answer
    ///     format.
    /// </summary>
    private static AiMessage BuildSystemMessage(
        IReadOnlyList<ClassifierPosition> positions,
        string? projectContext)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Ты — эксперт по классификатору строительных элементов.");
        builder.AppendLine(
            "Мы заполняем контекст позиций классификатора для Revit-модели строительного проекта: " +
            "для каждой позиции напиши, что это за элемент и когда его назначают.");
        builder.AppendLine();
        builder.AppendLine("Правила:");
        builder.AppendLine("1. Пиши по-русски, 2–4 предложения на каждую позицию.");
        builder.AppendLine(
            "2. Объясни, что это за строительный элемент (конструкция, материал, система) и в каких случаях объект модели относят к этой позиции.");
        builder.AppendLine("3. Опирайся на код и название позиции из справочника.");
        builder.AppendLine(
            "4. Не описывай позицию как узел иерархии или раздел классификатора — описывай сам строительный элемент.");
        builder.AppendLine("5. Не выдумывай другие коды и не добавляй markdown.");
        builder.AppendLine(
            "6. Описывай только коды, перечисленные в сообщении пользователя; полный список ниже — справочный контекст.");
        if (!string.IsNullOrWhiteSpace(projectContext))
            builder.AppendLine("7. Учитывай контекст проекта при выборе формулировок.");
        builder.AppendLine();
        builder.AppendLine("Позиции классификатора (код — название):");
        builder.AppendLine(PromptBuilder.DataBegin);

        foreach (var position in positions)
            AppendPosition(builder, position);

        builder.AppendLine(PromptBuilder.DataEndMarker);
        AppendProjectContext(builder, projectContext);
        builder.AppendLine();
        builder.AppendLine("Формат ответа:");
        builder.AppendLine("Верни строгий JSON-массив без markdown и пояснений:");
        builder.AppendLine("[{\"code\": \"21.02.01\", \"description\": \"…\"}]");
        builder.AppendLine(
            "Каждый объект содержит code и description. На каждую позицию — ровно один объект.");

        return new AiMessage("system", builder.ToString());
    }

    private static void AppendProjectContext(StringBuilder builder, string? projectContext)
    {
        if (string.IsNullOrWhiteSpace(projectContext)) return;

        builder.AppendLine();
        builder.AppendLine("Контекст проекта:");
        builder.AppendLine(PromptBuilder.DataBegin);
        builder.AppendLine(PromptBuilder.PrepareProjectContext(projectContext!));
        builder.AppendLine(PromptBuilder.DataEndMarker);
    }

    private static void AppendPosition(StringBuilder builder, ClassifierPosition position)
    {
        builder
            .Append("- ")
            .Append(PromptBuilder.Neutralize(position.Code.Trim()))
            .Append(" — ")
            .Append(FormatTitle(position.Title))
            .AppendLine();
    }

    private static string FormatTitle(string? title)
        => string.IsNullOrWhiteSpace(title) ? "—" : PromptBuilder.Neutralize(title!);

    /// <summary>Builds the user message: the instruction and the compact JSON array of codes.</summary>
    private static AiMessage BuildUserMessage(IReadOnlyList<ClassifierPosition> batch)
    {
        var codes = batch.Select(position => position.Code.Trim()).ToList();
        var payload = JsonSerializer.Serialize(codes, AssignerJson.CompactOptions);
        return new AiMessage("user", $"Опиши каждую позицию.\n{payload}");
    }

    /// <summary>Asks the model once, then once more when the response could not be read at all.</summary>
    private async Task<IReadOnlyList<(string Code, string Description)>?> RequestWithRetryAsync(
        IReadOnlyList<ClassifierPosition> batch,
        AiMessage systemMessage,
        HashSet<string> validCodes,
        string model,
        CancellationToken cancellationToken)
    {
        var parsed = await RequestDescriptionsAsync(batch, systemMessage, validCodes, model, cancellationToken)
            .ConfigureAwait(false);

        return parsed ?? await RequestDescriptionsAsync(
                batch, systemMessage, validCodes, model, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<(string Code, string Description)>?> RequestDescriptionsAsync(
        IReadOnlyList<ClassifierPosition> batch,
        AiMessage systemMessage,
        HashSet<string> validCodes,
        string model,
        CancellationToken cancellationToken)
    {
        AiMessage[] messages = [systemMessage, BuildUserMessage(batch)];
        var response = await _client
            .CompleteAsync(new AiRequest(model, messages, Temperature), cancellationToken)
            .ConfigureAwait(false);

        return PositionContextParser.Parse(ExtractContent(response), validCodes);
    }

    private static string ExtractContent(AiResponse? response)
    {
        var choices = response?.Choices;
        if (choices is null || choices.Count == 0) return string.Empty;

        return choices[0]?.Message?.Content ?? string.Empty;
    }

    /// <summary>
    ///     Projects the description dictionary onto the input order. A repeated code yields one row,
    ///     so the caller can map the result back by code without ambiguity.
    /// </summary>
    private static IReadOnlyList<(string Code, string Description)> CollectResult(
        IReadOnlyList<ClassifierPosition> positions,
        IReadOnlyDictionary<string, string> descriptions)
    {
        var result = new List<(string Code, string Description)>(descriptions.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var position in positions)
        {
            var code = position.Code.Trim();
            if (!seen.Add(code)) continue;

            if (descriptions.TryGetValue(code, out var description))
                result.Add((code, description));
        }

        return result;
    }
}
