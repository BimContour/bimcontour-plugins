using System.Collections.ObjectModel;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.ModelComparer.Core.Summary;
using BimContour.Revit.ModelComparer.Models;
using BimContour.Revit.ModelComparer.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     Represents the «Сравнение» tab: the two models to compare, the classification code parameter,
///     the geometry check, the comparison run and the summary of the last run.
/// </summary>
public sealed partial class CompareTabViewModel : ObservableObject
{
    private const string NoRunMessage = "Сравнение ещё не выполнялось.";
    private const string NoDocumentMessage = "Откройте документ, чтобы выполнить сравнение.";
    private const string NoSelectionMessage = "Выберите старую и новую модели.";
    private const string SameDocumentMessage = "Старая и новая модели совпадают — выберите разные документы.";
    private const string RunTitle = "Сравнение моделей";

    private readonly DocumentCatalogService _catalog;
    private readonly ModelComparisonService _comparison;
    private readonly ResultsTabViewModel _results;
    private readonly DashboardTabViewModel _dashboard;
    private readonly ParametersTabViewModel _parameters;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<CompareTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private OpenDocumentInfo? _originalDocument;
    [ObservableProperty] private OpenDocumentInfo? _modifiedDocument;
    [ObservableProperty] private string _codeParameterName = ModelComparerConstants.DefaultCodeParameterName;
    [ObservableProperty] private bool _includeLinkedElements;
    [ObservableProperty] private bool _includeGeometry = true;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private string _summaryText = NoRunMessage;
    [ObservableProperty] private string _linksSummary = string.Empty;
    [ObservableProperty] private bool _hasLinksSummary;

    /// <summary>Creates the tab view model.</summary>
    /// <param name="catalog">Lists the open project documents.</param>
    /// <param name="comparison">Reads both models and runs the comparison.</param>
    /// <param name="resultsTab">The results table filled by a run.</param>
    /// <param name="dashboardTab">The dashboard filled by a run.</param>
    /// <param name="parametersTab">The required-parameters tab filled by a run.</param>
    /// <param name="revit">Runs the comparison on the Revit main thread.</param>
    /// <param name="progress">The progress window shown during a run.</param>
    /// <param name="logger">The plugin log.</param>
    public CompareTabViewModel(
        DocumentCatalogService catalog,
        ModelComparisonService comparison,
        ResultsTabViewModel resultsTab,
        DashboardTabViewModel dashboardTab,
        ParametersTabViewModel parametersTab,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ILogger<CompareTabViewModel> logger)
    {
        _catalog = catalog;
        _comparison = comparison;
        _results = resultsTab;
        _dashboard = dashboardTab;
        _parameters = parametersTab;
        _revit = revit;
        _progress = progress;
        _logger = logger;

        RefreshDocumentsCommand = new RelayCommand(() => _revit.Post(RefreshDocuments), () => !IsBusy);
    }

    /// <summary>Raised on the UI thread after a successful comparison.</summary>
    public event Action? RunCompleted;

    /// <summary>The open project documents offered as the old and the new model.</summary>
    public ObservableCollection<OpenDocumentInfo> Documents { get; } = new();

    /// <summary>Reloads the document list on the Revit thread; bound to the «Обновить список» button.</summary>
    public IRelayCommand RefreshDocumentsCommand { get; }

    /// <summary>Keeps the UI application the comparison resolves the documents through.</summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>Restores the comparison parameters from the plugin settings.</summary>
    /// <param name="settings">The loaded plugin settings.</param>
    public void ApplySettings(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        CodeParameterName = NormalizeCodeParameterName(settings.CodeParameterName);
        IncludeLinkedElements = settings.IncludeLinkedElements;
        IncludeGeometry = settings.IncludeGeometry;
    }

    /// <summary>Writes the comparison parameters into the plugin settings.</summary>
    /// <param name="settings">The plugin settings to update.</param>
    public void ApplyTo(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        settings.CodeParameterName = NormalizeCodeParameterName(CodeParameterName);
        settings.IncludeLinkedElements = IncludeLinkedElements;
        settings.IncludeGeometry = IncludeGeometry;
    }

    /// <summary>
    ///     Reloads the list of open documents. The read runs on the calling thread, which must be the
    ///     Revit thread; the list is applied on the UI thread. The already chosen pair is kept by
    ///     document key; when exactly two documents are open and nothing is chosen yet, the first one
    ///     becomes the old model and the second one the new model.
    /// </summary>
    public void RefreshDocuments()
    {
        if (IsBusy) return;

        var uiApplication = _uiApplication;
        if (uiApplication is null) return;

        IReadOnlyList<OpenDocumentInfo> documents;
        try
        {
            documents = _catalog.GetOpenDocuments(uiApplication);
        }
        catch (Exception exception)
        {
            // A closing document may make the enumeration fail; the list stays as it was.
            _logger.LogWarning(exception, "ModelComparer: не удалось получить список открытых документов.");
            return;
        }

        _dispatcher.InvokeIfNeeded(() => ApplyDocuments(documents));
    }

    /// <summary>Runs the comparison of the two chosen models.</summary>
    [RelayCommand(CanExecute = nameof(CanCompare))]
    private void Compare()
    {
        if (IsBusy) return;

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoDocumentMessage, true);
            return;
        }

        var original = OriginalDocument;
        var modified = ModifiedDocument;
        if (original is null || modified is null)
        {
            SetStatus(NoSelectionMessage, true);
            return;
        }

        if (string.Equals(original.Key, modified.Key, StringComparison.Ordinal))
        {
            SetStatus(SameDocumentMessage, true);
            return;
        }

        var codeParameterName = NormalizeCodeParameterName(CodeParameterName);
        CodeParameterName = codeParameterName;

        var originalKey = original.Key;
        var modifiedKey = modified.Key;
        var includeLinkedElements = IncludeLinkedElements;
        var includeGeometry = IncludeGeometry;

        IsBusy = true;
        LinksSummary = string.Empty;
        HasLinksSummary = false;
        SetStatus("Сравнение моделей…", false);
        _progress.Show(RunTitle, uiApplication.MainWindowHandle);
        _revit.Post(() => RunComparison(
            uiApplication,
            originalKey,
            modifiedKey,
            codeParameterName,
            includeLinkedElements,
            includeGeometry));
    }

    private bool CanCompare() => !IsBusy;

    private void RunComparison(
        UIApplication uiApplication,
        string originalDocumentKey,
        string modifiedDocumentKey,
        string codeParameterName,
        bool includeLinkedElements,
        bool includeGeometry)
    {
        ComparisonRunResult? result = null;
        string? error = null;
        try
        {
            result = _comparison.Compare(
                uiApplication,
                originalDocumentKey,
                modifiedDocumentKey,
                codeParameterName,
                includeLinkedElements,
                includeGeometry,
                ReportProgress);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ModelComparer: сравнение моделей не выполнено.");
            error = $"Не удалось сравнить модели: {exception.Message}";
        }
        finally
        {
            // The progress window must be closed on the threads that own it before the UI is updated.
            _progress.Close();
        }

        _dispatcher.InvokeIfNeeded(() =>
        {
            IsBusy = false;

            if (result is null) SetStatus(error ?? "Не удалось сравнить модели.", true);
            else ApplyResult(result);
        });
    }

    private void ReportProgress(string message, int processed, int total) =>
        _progress.Report(message, processed, total);

    private void ApplyResult(ComparisonRunResult result)
    {
        var summary = result.Report.Summary;
        SummaryText = ComparisonSummaryText.Format(summary);

        if (result.IncludeLinkedElements)
        {
            LinksSummary = LinkSummaryText.Format(result.OriginalLinks, result.ModifiedLinks);
            HasLinksSummary = true;
        }

        _results.ShowReport(result);
        _dashboard.ShowReport(result);
        _parameters.ShowReport(result);

        SetStatus(
            summary.DifferenceCount == 0
                ? "Сравнение завершено: различий не найдено."
                : $"Сравнение завершено, расхождений: {summary.DifferenceCount}.",
            false);

        // The user came for the summary: the window switches to the dashboard.
        RunCompleted?.Invoke();
    }

    private void ApplyDocuments(IReadOnlyList<OpenDocumentInfo> documents)
    {
        var originalKey = OriginalDocument?.Key;
        var modifiedKey = ModifiedDocument?.Key;

        Documents.Clear();
        foreach (var document in documents) Documents.Add(document);

        OriginalDocument = FindByKey(documents, originalKey);
        ModifiedDocument = FindByKey(documents, modifiedKey);

        // Two open documents are the usual case: an old and a new version, so both are preselected.
        if (documents.Count == 2 && OriginalDocument is null && ModifiedDocument is null)
        {
            OriginalDocument = documents[0];
            ModifiedDocument = documents[1];
        }
    }

    private static OpenDocumentInfo? FindByKey(IReadOnlyList<OpenDocumentInfo> documents, string? key) =>
        key is null
            ? null
            : documents.FirstOrDefault(document => string.Equals(document.Key, key, StringComparison.Ordinal));

    private static string NormalizeCodeParameterName(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? ModelComparerConstants.DefaultCodeParameterName
            : (value ?? string.Empty).Trim();

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsError = isError;
    }

    partial void OnIsBusyChanged(bool value)
    {
        CompareCommand.NotifyCanExecuteChanged();
        RefreshDocumentsCommand.NotifyCanExecuteChanged();
    }
}
