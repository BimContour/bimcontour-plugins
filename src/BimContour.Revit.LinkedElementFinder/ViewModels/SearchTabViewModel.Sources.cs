using BimContour.Revit.LinkedElementFinder.Services.Abstractions;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     The source table of the «Поиск» tab: loading the models of the active document and the
///     selected/unloaded link handling.
/// </summary>
public sealed partial class SearchTabViewModel
{
    /// <summary>
    ///     Reloads the searchable models of the active document. Called on every window open; the
    ///     selection made in the table survives the reload.
    /// </summary>
    public void RefreshSources()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null) return;

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => ApplySourceFailure(NoDocumentMessage));
                    return;
                }

                var sources = _catalog.GetSources(document);
                var documentKey = DocumentIdentity.Key(document);
                _dispatcher.InvokeIfNeeded(() => ApplySources(sources, documentKey));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "LinkedElementFinder: не удалось получить список связанных моделей.");
                _dispatcher.InvokeIfNeeded(() => ApplySourceFailure($"Не удалось получить список моделей: {exception.Message}"));
            }
        });
    }

    /// <summary>
    ///     Reloads the catalog when the user switched to another document without reopening the window.
    ///     Called on every window activation; a cheap document-key comparison runs on the Revit thread,
    ///     so an unchanged document costs nothing and the table keeps its selection.
    /// </summary>
    public void RefreshSourcesIfDocumentChanged()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null) return;

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null) return;

                var documentKey = DocumentIdentity.Key(document);
                if (string.Equals(documentKey, _documentKey, StringComparison.Ordinal)) return;

                var sources = _catalog.GetSources(document);
                _dispatcher.InvokeIfNeeded(() => ApplySources(sources, documentKey));
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "LinkedElementFinder: смена документа не обработана.");
            }
        });
    }

    /// <summary>Checks or unchecks every source; used by the table header checkbox.</summary>
    public void SetAllSourcesSelected(bool selected)
    {
        foreach (var row in Sources)
            row.IsSelected = selected;

        ReportSourceSelection();
    }

    [RelayCommand]
    private void SelectAllSources() => SetAllSourcesSelected(true);

    [RelayCommand]
    private void SelectNoneSources() => SetAllSourcesSelected(false);

    [RelayCommand]
    private void InvertSources()
    {
        foreach (var row in Sources)
            row.IsSelected = !row.IsSelected;

        ReportSourceSelection();
    }

    private bool CanLoadSelectedSource() => !IsBusy && SelectedSource is { IsHostDocument: false, IsLoaded: false };

    /// <summary>
    ///     Loads the link selected in the source table. The row button loads exactly the clicked row,
    ///     so a user does not have to select the row first.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanLoadSelectedSource))]
    private void LoadSelectedSource()
    {
        if (SelectedSource is not { } row) return;

        LoadSource(row);
    }

    [RelayCommand]
    private void LoadSource(SourceRowViewModel? row)
    {
        if (row is null || row.IsHostDocument || row.IsLoaded) return;

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoDocumentMessage, true);
            return;
        }

        var sourceKey = row.Key;
        var sourceName = row.Name;
        IsBusy = true;

        _revit.Post(() =>
        {
            var document = uiApplication.ActiveUIDocument?.Document;
            if (document is null)
            {
                _dispatcher.InvokeIfNeeded(() =>
                {
                    IsBusy = false;
                    SetStatus(NoDocumentMessage, true);
                });
                return;
            }

            bool loaded;
            string? error = null;
            try
            {
                loaded = _catalog.TryLoad(document, sourceKey, out error);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "LinkedElementFinder: не удалось загрузить связь {SourceKey}.", sourceKey);
                loaded = false;
                error = exception.Message;
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                IsBusy = false;

                if (loaded)
                {
                    var target = Sources.FirstOrDefault(candidate =>
                        string.Equals(candidate.Key, sourceKey, StringComparison.Ordinal));
                    if (target is not null) target.IsLoaded = true;

                    SetStatus($"Связь «{sourceName}» загружена.", false);
                    return;
                }

                SetStatus($"Не удалось загрузить связь «{sourceName}»: {error}", true);
            });
        });
    }

    private void ApplySourceFailure(string message)
    {
        _sourcesLoaded = false;
        Sources.Clear();
        SelectedSource = null;
        SetStatus(message, true);
    }

    private void ApplySources(IReadOnlyList<LinkSourceItem> sources, string? documentKey)
    {
        _documentKey = documentKey;
        var previousSelection = Sources.ToDictionary(row => row.Key, row => row.IsSelected, StringComparer.Ordinal);
        var savedSelection = new HashSet<string>(_selectedSourceKeys, StringComparer.Ordinal);
        Sources.Clear();

        foreach (var item in sources)
        {
            var row = new SourceRowViewModel(item);
            row.IsSelected = previousSelection.TryGetValue(item.Key, out var isSelected)
                ? isSelected
                : IsSelectedBySettings(row, savedSelection);
            Sources.Add(row);
        }

        _sourcesLoaded = true;
        SelectedSource = Sources.FirstOrDefault();
        ReportSourceSummary();
    }

    private void ApplySourceSelection()
    {
        var savedSelection = new HashSet<string>(_selectedSourceKeys, StringComparer.Ordinal);

        foreach (var row in Sources)
            row.IsSelected = IsSelectedBySettings(row, savedSelection);

        ReportSourceSelection();
    }

    private bool IsSelectedBySettings(SourceRowViewModel row, HashSet<string> savedSelection)
    {
        if (savedSelection.Count > 0) return savedSelection.Contains(row.Key);

        return DefaultSelected(row);
    }

    private bool DefaultSelected(SourceRowViewModel row) =>
        row.IsHostDocument ? _loadedSettings?.IncludeHostDocumentByDefault ?? false : true;

    private void ReportSourceSummary()
    {
        var unloaded = Sources.Count(row => !row.IsLoaded);
        var message = unloaded == 0
            ? $"Моделей для поиска: {Sources.Count}."
            : $"Моделей для поиска: {Sources.Count}, не загружено связей: {unloaded}.";

        SetStatus(message, false);
    }

    private void ReportSourceSelection()
    {
        if (!_sourcesLoaded) return;

        var selected = Sources.Count(row => row.IsSelected);
        SetStatus($"Отмечено моделей: {selected} из {Sources.Count}.", false);
    }
}
