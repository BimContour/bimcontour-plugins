using System.IO;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Library;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The AI half of the «Позиции» tab: fills the empty descriptions through the provider from the
///     settings. The fill itself does not publish the working set; the user reviews the table and
///     presses «Применить набор».
/// </summary>
public sealed partial class PositionsTabViewModel
{
    private CancellationTokenSource? _fillCts;

    [ObservableProperty] private bool _isFilling;

    [RelayCommand(CanExecute = nameof(CanFillWithAi))]
    private async Task FillWithAiAsync()
    {
        var rows = GetFillTarget();
        if (rows.Count == 0) return;

        // The document key is read on the UI thread now: the fill runs on a worker thread where
        // touching the Revit application is not allowed.
        var documentKey = DocumentIdentity.Key(_uiApplication?.ActiveUIDocument?.Document);

        var settings = _settings.Load();
        using var cancellation = new CancellationTokenSource();
        _fillCts = cancellation;

        IsFilling = true;
        SetStatus($"Заполнение позиций: 0/{rows.Count}", StatusMessageType.Info);

        try
        {
            var filled = await FillAsync(rows, documentKey, settings, cancellation.Token).ConfigureAwait(true);
            ReportFillOutcome(ApplyFilledDescriptions(rows, filled));
        }
        catch (OperationCanceledException)
        {
            SetStatus("Заполнение отменено.", StatusMessageType.Info);
        }
        catch (AiClientException exception)
        {
            SetStatus($"Ошибка ИИ: {exception.Message}", StatusMessageType.Error);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "Не удалось заполнить позиции с помощью ИИ: {Message}", exception.Message);
            SetStatus($"Ошибка заполнения: {exception.Message}", StatusMessageType.Error);
        }
        finally
        {
            _fillCts = null;
            IsFilling = false;
        }
    }

    /// <summary>
    ///     Stops the running fill: the pending provider request is cancelled and its descriptions are
    ///     discarded. Called by the «Отмена» button and on plugin shutdown.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCancelFill))]
    public void CancelFill() => _fillCts?.Cancel();

    /// <summary>
    ///     Returns the rows the fill applies to, or an empty list after explaining why there is
    ///     nothing to do.
    /// </summary>
    private IReadOnlyList<PositionRowViewModel> GetFillTarget()
    {
        if (Positions.Count == 0)
        {
            SetStatus("Нет позиций: соберите рабочий набор на вкладке «Коды».", StatusMessageType.Error);
            return Array.Empty<PositionRowViewModel>();
        }

        // Only rows the user left empty: a description typed meanwhile is never overwritten.
        var rows = Positions
            .Where(row => string.IsNullOrWhiteSpace(row.Description))
            .ToList();

        if (rows.Count == 0)
            SetStatus("Все позиции уже заполнены.", StatusMessageType.Info);

        return rows;
    }

    private void ReportFillOutcome(int applied) => SetStatus(
        applied == 0
            ? "ИИ не заполнил ни одной позиции."
            : $"ИИ заполнил {applied} позиций. Нажмите „Применить набор“, чтобы опубликовать.",
        applied == 0 ? StatusMessageType.Error : StatusMessageType.Info);

    /// <summary>
    ///     Calls the provider off the UI thread with the project context read from the per-document
    ///     store. The transport belongs to this operation and is disposed when it finishes; the
    ///     cancellation source belongs to the fill command.
    /// </summary>
    private async Task<IReadOnlyList<(string Code, string Description)>> FillAsync(
        IReadOnlyList<PositionRowViewModel> rows,
        string? documentKey,
        AppSettings settings,
        CancellationToken cancellationToken)
    {
        var baseUrl = string.IsNullOrWhiteSpace(settings.AiBaseUrl)
            ? AppSettings.DefaultAiBaseUrl
            : settings.AiBaseUrl;
        var model = string.IsNullOrWhiteSpace(settings.AiModel)
            ? AppSettings.DefaultAiModel
            : settings.AiModel;

        using var http = AiClientFactory.CreateHttpClient();
        var client = new OpenAiCompatibleClient(
            http, baseUrl, settings.AiApiKey ?? string.Empty, model, settings.RequestTimeoutSeconds);

        var service = new PositionContextService(client);
        var positions = rows.Select(row => row.ToPosition()).ToList();
        var batchSize = settings.BatchSize > 0 ? settings.BatchSize : AppSettings.DefaultBatchSize;
        var progress = new Progress<AiProgress>(value => _dispatcher.InvokeIfNeeded(() =>
            SetStatus(
                $"Заполнение позиций: {value.ProcessedElements}/{value.TotalElements}",
                StatusMessageType.Info)));

        return await Task.Run(
                async () =>
                {
                    var projectContext = LoadProjectContext(documentKey, cancellationToken);
                    return await service.FillAsync(
                            positions, projectContext, model, batchSize, progress, cancellationToken)
                        .ConfigureAwait(false);
                },
                cancellationToken)
            .ConfigureAwait(true);
    }

    /// <summary>
    ///     Reads the document's context files and merges them with the built-in rules through the
    ///     shared composer, so the position descriptions see the same «Контекст проекта» as the code
    ///     assignment. Runs off the UI thread. Each file is cut at
    ///     <see cref="PromptBuilder.MaxContextFileCharacters" /> and the assembled text at
    ///     <see cref="PromptBuilder.MaxProjectContextLength" />.
    /// </summary>
    private string? LoadProjectContext(string? documentKey, CancellationToken cancellationToken)
    {
        var parts = new List<(string FileName, string? Content)>();

        if (documentKey is not null && documentKey.Length > 0)
        {
            foreach (var file in _contextStore.ListFiles(documentKey))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    parts.Add((file.FileName, _contextStore.ReadFileHead(
                        documentKey, file.FileName, PromptBuilder.MaxContextFileCharacters)));
                }
                catch (Exception exception)
                    when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    _logger.LogWarning(
                        exception,
                        "Не удалось прочитать файл контекста «{File}»",
                        file.FileName);
                }
            }
        }

        return ProjectContextComposer.Compose(parts);
    }

    /// <summary>
    ///     Writes the received descriptions into the current rows that are still empty. Only the
    ///     codes of the snapshot the provider was asked about are targets, so a row that appeared
    ///     while the fill was running stays untouched. A description the user typed meanwhile is
    ///     never overwritten.
    /// </summary>
    private int ApplyFilledDescriptions(
        IReadOnlyList<PositionRowViewModel> snapshot,
        IReadOnlyList<(string Code, string Description)> filled)
    {
        var targetCodes = new HashSet<string>(
            snapshot.Select(row => row.Code), StringComparer.Ordinal);
        var rowsByCode = new Dictionary<string, PositionRowViewModel>(StringComparer.Ordinal);
        foreach (var row in Positions) rowsByCode[row.Code] = row;

        var applied = 0;

        foreach (var (code, description) in filled)
        {
            if (!targetCodes.Contains(code)) continue;
            if (!rowsByCode.TryGetValue(code, out var row)) continue;
            if (!string.IsNullOrWhiteSpace(row.Description)) continue;

            row.Description = description;
            applied++;
        }

        return applied;
    }

    private bool CanFillWithAi() => !IsFilling;

    private bool CanCancelFill() => IsFilling;

    partial void OnIsFillingChanged(bool value)
    {
        FillWithAiCommand.NotifyCanExecuteChanged();
        CancelFillCommand.NotifyCanExecuteChanged();
        ClearDescriptionsCommand.NotifyCanExecuteChanged();
    }
}
