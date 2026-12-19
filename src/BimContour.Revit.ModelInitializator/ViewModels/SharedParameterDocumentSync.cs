using System.IO;
using System.Text;
using System.Windows.Threading;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Keeps the parameters table in sync with the document: reads the ФОП definitions and their
///     presence in the model, loads and removes the selected parameters, and reclassifies the rows
///     after a document change. Results are collected and shown as a single summary per operation.
/// </summary>
public sealed partial class SharedParameterDocumentSync
{
    private readonly SharedParameterService _sharedParameters;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly NotificationService _notify;
    private readonly JsonSettingsStore<AppSettings> _settings;
    private readonly ParametersTableViewModel _table;
    private readonly SharedParameterFileReader _reader = new SharedParameterFileReader();
    private readonly ParameterStatusClassifier _classifier = new ParameterStatusClassifier();
    private readonly ILogger _logger;
    private readonly Func<string> _getPath;
    private readonly Func<Document?> _getDocument;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    public SharedParameterDocumentSync(
        SharedParameterService sharedParameters,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        NotificationService notify,
        JsonSettingsStore<AppSettings> settings,
        ParametersTableViewModel table,
        ILogger logger,
        Func<string> getPath,
        Func<Document?> getDocument)
    {
        _sharedParameters = sharedParameters;
        _revit = revit;
        _progress = progress;
        _notify = notify;
        _settings = settings;
        _table = table;
        _logger = logger;
        _getPath = getPath;
        _getDocument = getDocument;
    }

    /// <summary>
    ///     Reloads the ФОП definitions and their presence in the document into the table.
    /// </summary>
    [RelayCommand]
    public void Refresh()
    {
        _lastReadSucceeded = false;
        _table.Reset();

        var path = _getPath();
        var document = _getDocument();
        if (string.IsNullOrWhiteSpace(path) || document is null) return;

        if (!File.Exists(path))
        {
            _notify.Error($"Файл ФОП не найден: {path}");
            return;
        }

        var readResult = ReadFile(path);
        if (readResult is null) return;

        var definitions = readResult.Definitions;

        // An empty ФОП has nothing to classify against the document. Skip Revit's
        // OpenSharedParameterFile entirely — opening a just-created file here crashed Revit.
        if (definitions.Count == 0)
        {
            _logger.LogInformation("ФОП {Path} пуст — пропускаем чтение через Revit", path);
            _table.CompleteRefresh();
            _lastReadSucceeded = true;
            return;
        }

        // On a classification error the rows added so far stay hidden, as they did before the split:
        // the table is only refreshed after a fully read set of definitions.
        if (Populate(definitions, document, path))
        {
            _table.CompleteRefresh();
            _lastReadSucceeded = true;
        }
    }

    /// <summary>
    ///     Loads the selected visible parameters into the document, then reclassifies the rows.
    /// </summary>
    [RelayCommand]
    private void Load()
    {
        var document = _getDocument();
        if (document is null) return;

        var path = _getPath();
        var selected = _table.SelectedItems;
        if (selected.Count == 0)
        {
            _notify.Info("Не выбрано ни одного параметра.");
            return;
        }

        _progress.Show("Загрузка общих параметров", ProgressOwnerHandle);
        _revit.Post(() => LoadItems(document, path, selected));
    }

    /// <summary>
    ///     Removes the selected visible parameters from the document, then reclassifies the rows.
    /// </summary>
    [RelayCommand]
    private void Delete()
    {
        var document = _getDocument();
        if (document is null) return;

        var selected = _table.SelectedItems;
        if (selected.Count == 0)
        {
            _notify.Info("Не выбрано ни одного параметра.");
            return;
        }

        _revit.Post(() => DeleteItems(document, selected));
    }

    /// <summary>
    ///     The Revit main window handle — Revit is the process hosting the plugin.
    /// </summary>
    private static IntPtr ProgressOwnerHandle => System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;

    private bool Populate(IReadOnlyList<SharedParameterDefinition> definitions, Document document, string path)
    {
        var groups = _settings.Load().ParameterGroups ?? new Dictionary<string, ParameterTargetGroup>();
        try
        {
            var definitionTypes = _sharedParameters.GetDefinitionDataTypes(document, path);
            var existing = _sharedParameters.GetExisting(document);
            var existingTypes = existing.ToDictionary(pair => pair.Key, pair => pair.Value.TypeId, StringComparer.OrdinalIgnoreCase);
            var duplicateNames = _sharedParameters.GetDuplicateNames(document);
            var presence = _classifier.Classify(definitions, definitionTypes, existingTypes, duplicateNames);
            var projectIssues = _sharedParameters.GetProjectIssues(document, definitions);

            foreach (var definition in definitions)
            {
                existing.TryGetValue(definition.Name, out var info);
                groups.TryGetValue(definition.Guid.ToString("D"), out var targetGroup);
                _table.AddItem(new ParameterItemViewModel(
                    definition,
                    presence[definition.Guid],
                    info?.BindingKind ?? "Экземпляр",
                    info?.Label ?? string.Empty,
                    targetGroup)
                {
                    ProjectNote = NoteFor(projectIssues, definition)
                });
            }

            return true;
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось прочитать типы из ФОП: {exception.Message}");
            return false;
        }
    }

    private void LoadItems(Document document, string path, IReadOnlyList<ParameterItemViewModel> items)
    {
        string message;
        var hasError = false;
        try
        {
            // The encoding is checked again on the Revit thread: the file may change after the
            // table was refreshed.
            var readResult = _reader.ReadWithDiagnostics(path);
            if (readResult.Definitions.Count == 0)
            {
                hasError = true;
                message = "ФОП пуст — загружать нечего.";
            }
            else if (readResult.EncodingIssue is not null)
            {
                hasError = true;
                message = EncodingMessage(readResult.EncodingIssue);
            }
            else
            {
                message = LoadDefinitions(document, path, items, out hasError);
            }
        }
        catch (Exception exception)
        {
            hasError = true;
            message = $"Не удалось загрузить параметры: {exception.Message}";
        }
        finally
        {
            // The progress window must not cover the result notification.
            _progress.Close();
        }

        Finish(document, message, hasError);
    }

    private void DeleteItems(Document document, IReadOnlyList<ParameterItemViewModel> items)
    {
        var log = new StringBuilder();
        var hasError = false;
        var removed = 0;
        foreach (var item in items)
        {
            var parameter = item.Parameter;
            try
            {
                if (!_sharedParameters.Delete(document, parameter))
                {
                    log.AppendLine($"Параметр «{parameter.Name}» не найден в проекте — нечего удалять.");
                    continue;
                }

                removed++;
                log.AppendLine($"Параметр «{parameter.Name}» удалён из модели.");
            }
            catch (Exception exception)
            {
                hasError = true;
                log.AppendLine($"Не удалось удалить параметр «{parameter.Name}»: {exception.Message}");
            }
        }

        log.Append($"Удалено параметров: {removed}.");
        Finish(document, log.ToString(), hasError);
    }

    private void Finish(Document document, string log, bool hasError)
    {
        _dispatcher.InvokeIfNeeded(() =>
        {
            Reclassify(document);
            if (hasError) _notify.Error(log);
            else _notify.Info(log);
        });
    }

    /// <summary>
    ///     Re-reads the document bindings and updates each row's presence in place, so unsaved inline
    ///     edits survive a load/remove from the document.
    /// </summary>
    private void Reclassify(Document document)
    {
        var path = _getPath();
        if (string.IsNullOrEmpty(path) || _table.AllItems.Count == 0) return;

        try
        {
            // Revit crashed opening an empty shared parameter file; the rows keep their last status.
            if (_reader.ReadWithDiagnostics(path).Definitions.Count == 0) return;

            var itemDefinitions = _table.AllItems.Select(item => item.Parameter).ToList();
            var definitionTypes = _sharedParameters.GetDefinitionDataTypes(document, path);
            var existing = _sharedParameters.GetExisting(document);
            var existingTypes = existing.ToDictionary(pair => pair.Key, pair => pair.Value.TypeId, StringComparer.OrdinalIgnoreCase);
            var duplicateNames = _sharedParameters.GetDuplicateNames(document);
            var presence = _classifier.Classify(itemDefinitions, definitionTypes, existingTypes, duplicateNames);
            var projectIssues = _sharedParameters.GetProjectIssues(document, itemDefinitions);

            foreach (var item in _table.AllItems)
            {
                existing.TryGetValue(item.Parameter.Name, out var info);
                item.Presence = presence[item.Parameter.Guid];
                item.BindingKind = info?.BindingKind ?? "Экземпляр";
                item.ExistingTypeLabel = info?.Label ?? string.Empty;
                item.ProjectNote = NoteFor(projectIssues, item.Parameter);
            }
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось обновить статусы: {exception.Message}");
        }
    }
}
