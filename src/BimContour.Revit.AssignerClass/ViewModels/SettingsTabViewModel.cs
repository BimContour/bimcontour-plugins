using System.Windows.Threading;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     Represents the «Настройки» tab: the AI provider, the target parameter, batch/timeout values,
///     the number of parallel AI requests, the by-type classification mode and the library location.
///     Values are edited in the form and persisted by «Сохранить»; «Проверить соединение» probes the
///     provider with the values currently in the form.
/// </summary>
public sealed partial class SettingsTabViewModel : StatusViewModelBase
{
    /// <summary>
    ///     The connection probe is a reachability check, not an AI call, so it stays short no matter
    ///     what the request timeout is set to.
    /// </summary>
    private const int ProbeTimeoutSeconds = 15;

    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    [ObservableProperty] private string _aiBaseUrl = AppSettings.DefaultAiBaseUrl;

    /// <summary>
    ///     The API token. Written by the view's PasswordBox (a PasswordBox cannot bind) and never
    ///     logged; it is persisted in plain text, as the tab caption warns.
    /// </summary>
    [ObservableProperty] private string _aiApiKey = string.Empty;

    [ObservableProperty] private string _aiModel = AppSettings.DefaultAiModel;
    [ObservableProperty] private string _parameterName = AppSettings.DefaultParameterName;
    [ObservableProperty] private int _batchSize = AppSettings.DefaultBatchSize;
    [ObservableProperty] private int _requestTimeoutSeconds = 120;
    [ObservableProperty] private int _aiConcurrency = AppSettings.DefaultAiConcurrency;

    /// <summary>
    ///     Whether a code assigned to an already coded type overwrites the code in place instead of
    ///     creating a type duplicate and reassigning every instance.
    /// </summary>
    [ObservableProperty] private bool _overwriteTypeCodes = true;

    [ObservableProperty] private string _libraryPath = AppSettings.DefaultLibraryPath;
    [ObservableProperty] private bool _isCheckingConnection;

    /// <summary>
    ///     Whether the model is small enough for the single-request mode; the two radio buttons bind
    ///     to this property and its inverse.
    /// </summary>
    [ObservableProperty] private bool _isSmallModel;

    /// <summary>The inverse of <see cref="IsSmallModel" /> for the second radio button.</summary>
    public bool IsLargeModel
    {
        get => !IsSmallModel;
        set => IsSmallModel = !value;
    }

    /// <summary>
    ///     Creates the tab view model with the settings store shared with the window.
    /// </summary>
    public SettingsTabViewModel(JsonSettingsStore<AppSettings> settings)
    {
        _settings = settings;
    }

    /// <summary>
    ///     Raised by <see cref="BrowseLibraryPathCommand" />. The view handles it with a folder
    ///     picker and writes the result back to <see cref="LibraryPath" />, so the view model stays
    ///     free of WinForms.
    /// </summary>
    public event EventHandler? BrowseLibraryPathRequested;

    /// <summary>
    ///     Fills the form from the persisted settings. Called on every window open.
    /// </summary>
    public void Initialize()
    {
        var settings = _settings.Load();

        // A hand-edited settings.json can hold nulls; the form must never see them.
        AiBaseUrl = settings.AiBaseUrl ?? string.Empty;
        AiApiKey = settings.AiApiKey ?? string.Empty;
        AiModel = settings.AiModel ?? string.Empty;
        ParameterName = settings.ParameterName ?? string.Empty;
        BatchSize = settings.BatchSize;
        RequestTimeoutSeconds = settings.RequestTimeoutSeconds;
        AiConcurrency = settings.AiConcurrency;
        OverwriteTypeCodes = settings.OverwriteTypeCodes;
        LibraryPath = settings.LibraryPath ?? string.Empty;
        IsSmallModel = settings.ModelSizeMode == ModelSizeMode.Small;

        SetStatus(string.Empty, StatusMessageType.Info);
    }

    [RelayCommand]
    private void BrowseLibraryPath() => BrowseLibraryPathRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Save()
    {
        if (!TryValidate(out var baseUrl, out var error))
        {
            SetStatus($"Ошибка: {error}", StatusMessageType.Error);
            return;
        }

        ApplySettings(baseUrl);
        SetStatus("Настройки сохранены.", StatusMessageType.Info);
    }

    /// <summary>Validates the form values; the message names the first invalid field.</summary>
    private bool TryValidate(out string baseUrl, out string error)
    {
        if (!TryGetValidatedBaseUrl(out baseUrl, out error)) return false;

        if (BatchSize <= 0)
        {
            error = "размер батча должен быть больше нуля.";
            return false;
        }

        if (RequestTimeoutSeconds <= 0)
        {
            error = "таймаут запроса должен быть больше нуля.";
            return false;
        }

        if (AiConcurrency < 1 || AiConcurrency > AppSettings.MaxAiConcurrency)
        {
            error = $"число параллельных запросов — от 1 до {AppSettings.MaxAiConcurrency}.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(ParameterName))
        {
            error = "укажите имя параметра.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(LibraryPath))
        {
            error = "укажите путь библиотеки.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     Load-modify-save: the store object also carries the window geometry and column widths.
    /// </summary>
    private void ApplySettings(string baseUrl)
    {
        var settings = _settings.Load();
        settings.AiBaseUrl = baseUrl;
        settings.AiApiKey = (AiApiKey ?? string.Empty).Trim();
        settings.AiModel = (AiModel ?? string.Empty).Trim();
        settings.ParameterName = ParameterName.Trim();
        settings.BatchSize = BatchSize;
        settings.RequestTimeoutSeconds = RequestTimeoutSeconds;
        settings.AiConcurrency = AiConcurrency;
        settings.OverwriteTypeCodes = OverwriteTypeCodes;
        settings.LibraryPath = LibraryPath.Trim();
        settings.ModelSizeMode = IsSmallModel ? ModelSizeMode.Small : ModelSizeMode.Large;
        _settings.Save(settings);
    }

    [RelayCommand(CanExecute = nameof(CanCheckConnection))]
    private async Task CheckConnectionAsync()
    {
        if (!TryGetValidatedBaseUrl(out var baseUrl, out var error))
        {
            SetStatus($"Ошибка: {error}", StatusMessageType.Error);
            return;
        }

        IsCheckingConnection = true;
        SetStatus("Проверка соединения…", StatusMessageType.Info);

        // Probe with the values currently in the form, not the saved ones. Captured before leaving
        // the UI thread; the client itself never logs the token.
        var apiKey = (AiApiKey ?? string.Empty).Trim();
        var model = string.IsNullOrWhiteSpace(AiModel) ? AppSettings.DefaultAiModel : AiModel.Trim();

        try
        {
            var outcome = await ProbeAsync(baseUrl, apiKey, model).ConfigureAwait(true);
            _dispatcher.InvokeIfNeeded(() => ReportProbeOutcome(outcome));
        }
        catch (Exception exception)
        {
            _dispatcher.InvokeIfNeeded(() =>
                SetStatus($"Ошибка проверки: {exception.Message}", StatusMessageType.Error));
        }
        finally
        {
            _dispatcher.InvokeIfNeeded(() => IsCheckingConnection = false);
        }
    }

    /// <summary>
    ///     Probes the provider off the UI thread. <see langword="null" /> means the probe timed out:
    ///     not a verdict about the URL or the credentials.
    /// </summary>
    private static Task<bool?> ProbeAsync(string baseUrl, string apiKey, string model)
    {
        return Task.Run(async () =>
        {
            // The probe owns the timeout: a single cancellation source, so there is no race
            // between the probe limit and the client's per-request timer (timeoutSeconds: 0).
            using var http = AiClientFactory.CreateHttpClient();
            var client = new OpenAiCompatibleClient(http, baseUrl, apiKey, model, timeoutSeconds: 0);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(ProbeTimeoutSeconds));

            try
            {
                return await client.IsReachableAsync(cts.Token).ConfigureAwait(false)
                    ? (bool?)true
                    : false;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        });
    }

    private void ReportProbeOutcome(bool? outcome) => SetStatus(
        outcome switch
        {
            true => "Соединение установлено.",
            false => "Провайдер недоступен (проверьте URL и токен).",
            null => "Провайдер недоступен (таймаут проверки).",
        },
        outcome == true ? StatusMessageType.Info : StatusMessageType.Error);

    private bool CanCheckConnection() => !IsCheckingConnection;

    partial void OnIsCheckingConnectionChanged(bool value) => CheckConnectionCommand.NotifyCanExecuteChanged();

    partial void OnIsSmallModelChanged(bool value) => OnPropertyChanged(nameof(IsLargeModel));

    private bool TryGetValidatedBaseUrl(out string url, out string error)
    {
        url = (AiBaseUrl ?? string.Empty).Trim();

        if (url.Length == 0)
        {
            error = "укажите URL провайдера.";
            return false;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = "URL провайдера должен быть абсолютным адресом http(s).";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
