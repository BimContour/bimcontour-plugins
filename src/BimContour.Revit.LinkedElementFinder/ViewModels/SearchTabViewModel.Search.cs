using System.Globalization;
using System.Windows;
using BimContour.Revit.LinkedElementFinder.Core.Ids;
using BimContour.Revit.LinkedElementFinder.Core.Results;
using BimContour.Revit.LinkedElementFinder.Services.Abstractions;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     The search commands of the «Поиск» tab: the id list, the find runs and the interactive
///     «Указать в модели» operation.
/// </summary>
public sealed partial class SearchTabViewModel
{
    private const string InvalidIdListMessage =
        "Введите Id элементов: числа через пробел, запятую или точку с запятой; диапазон записывается как 100-120.";

    private const string NoSourcesSelectedMessage = "Отметьте хотя бы одну модель в таблице источников.";

    private const string NoLoadedSourcesMessage =
        "Все отмеченные связи не загружены — загрузите их кнопкой «Загрузить связь».";

    private const string PickCancelledMessage =
        "Элемент не указан: выберите элемент связанной модели или нажмите Esc.";

    private const string NoClipboardTextMessage = "В буфере обмена нет текста.";

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Find() => RunSearch(showInView: false);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void FindAndShow() => RunSearch(showInView: true);

    private bool CanRun() => !IsBusy;

    private void RunSearch(bool showInView)
    {
        if (IsBusy) return;

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoDocumentMessage, true);
            return;
        }

        var parsed = ElementIdListParser.Parse(IdsText, ElementIdListParser.DefaultMaxCount);
        var selectedKeys = Sources.Where(row => row.IsSelected).Select(row => row.Key).ToList();
        var unloadedCount = Sources.Count(row => row.IsSelected && !row.IsLoaded);

        if (!parsed.HasIds)
        {
            SetStatus(InvalidIdListMessage, true);
            return;
        }

        if (selectedKeys.Count == 0)
        {
            SetStatus(NoSourcesSelectedMessage, true);
            return;
        }

        if (selectedKeys.Count == unloadedCount)
        {
            SetStatus(NoLoadedSourcesMessage, true);
            return;
        }

        var settings = CurrentSettings();
        var request = new LinkedSearchRequest(selectedKeys, parsed.Ids);
        var requestedCount = parsed.Ids.Count;
        var invalidCount = parsed.InvalidTokens.Count;
        var truncated = parsed.Truncated;

        IsBusy = true;
        _revit.Post(() =>
        {
            IReadOnlyList<LinkedSearchRow> rows;
            var documentKey = string.Empty;
            try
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

                documentKey = DocumentIdentity.Key(document);

                // The window is modeless and the source keys belong to the document that filled the
                // table. After a document switch the cached keys match nothing, so the catalog is
                // reloaded and the user is asked to repeat the search instead of getting «Не найден»
                // for every id.
                if (!string.Equals(documentKey, _documentKey, StringComparison.Ordinal))
                {
                    var sources = _catalog.GetSources(document);
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        ApplySources(sources, documentKey);
                        IsBusy = false;
                        SetStatus("Активный документ изменился — список моделей обновлён, повторите поиск.", true);
                    });
                    return;
                }

                rows = _searchService.Search(document, request);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "LinkedElementFinder: поиск по Id не выполнен.");
                _dispatcher.InvokeIfNeeded(() =>
                {
                    IsBusy = false;
                    SetStatus($"Не удалось выполнить поиск: {exception.Message}", true);
                });
                return;
            }

            var summary = SearchSummaryCalculator.Calculate(rows, requestedCount, unloadedCount);
            ViewShowResult? showResult = null;
            if (showInView)
            {
                try
                {
                    showResult = _viewService.Show(uiApplication, rows, settings);
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "LinkedElementFinder: не удалось показать найденные элементы в 3D.");
                    showResult = ViewShowResult.Failed(exception.Message);
                }
            }

            var message = BuildSearchStatus(summary, showResult, invalidCount, truncated, settings.OpenViewAfterSearch);
            var isError = summary.Errors > 0 || showResult is { Success: false };

            _dispatcher.InvokeIfNeeded(() =>
            {
                _results.ShowRows(rows, summary, documentKey);
                IsBusy = false;
                SetStatus(message, isError);
            });
        });
    }

    private static string BuildSearchStatus(
        SearchSummary summary,
        ViewShowResult? showResult,
        int invalidCount,
        bool truncated,
        bool viewOpened)
    {
        var parts = new List<string> { SearchSummaryText.Format(summary) };

        if (truncated)
            parts.Add($"Взяты первые {ElementIdListParser.DefaultMaxCount} Id.");

        if (invalidCount > 0)
            parts.Add($"Не распознано значений: {invalidCount}.");

        switch (showResult)
        {
            case null:
                break;
            case { Success: true, ViewName: { Length: > 0 } viewName } when viewOpened:
                parts.Add($"Открыт 3D-вид «{viewName}».");
                break;
            case { Success: true, ViewName: { Length: > 0 } viewName }:
                parts.Add($"3D-вид «{viewName}» подготовлен (открытие отключено в настройках).");
                break;
            case { Success: true } when !viewOpened:
                parts.Add("3D-вид подготовлен (открытие отключено в настройках).");
                break;
            case { Success: true }:
                parts.Add("Результаты открыты в 3D-виде.");
                break;
            case { Success: false, Message: { Length: > 0 } failure }:
                parts.Add($"Не удалось показать в 3D: {failure}");
                break;
            case { Success: false }:
                parts.Add("Не удалось показать результаты в 3D-виде.");
                break;
        }

        return string.Join(" ", parts);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void PickInModel()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoDocumentMessage, true);
            return;
        }

        WindowVisibility?.Invoke(false);
        IsBusy = true;

        _revit.Post(() =>
        {
            PickedLinkedElement? picked = null;
            string? failure = null;

            try
            {
                picked = _picker.Pick(uiApplication);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "LinkedElementFinder: не удалось указать элемент в связанной модели.");
                failure = exception.Message;
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                IsBusy = false;
                WindowVisibility?.Invoke(true);

                if (failure is not null)
                {
                    SetStatus($"Не удалось указать элемент: {failure}", true);
                    return;
                }

                if (picked is null)
                {
                    SetStatus(PickCancelledMessage, false);
                    return;
                }

                ApplyPickedElement(picked);
            });
        });
    }

    private void ApplyPickedElement(PickedLinkedElement picked)
    {
        IdsText = picked.ElementId.ToString(CultureInfo.InvariantCulture);
        PickedElementMessage = DescribePickedElement(picked);

        var source = Sources.FirstOrDefault(row => string.Equals(row.Key, picked.SourceKey, StringComparison.Ordinal));
        if (source is not null)
        {
            source.IsSelected = true;
            SelectedSource = source;
        }

        SetStatus($"Указан элемент связи «{picked.SourceName}»: Id {picked.ElementId}.", false);
    }

    private static string DescribePickedElement(PickedLinkedElement picked)
    {
        var details = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(picked.CategoryName)) details.Add(picked.CategoryName!);
        if (!string.IsNullOrWhiteSpace(picked.ElementName)) details.Add(picked.ElementName!);

        return details.Count == 0 ? string.Empty : string.Join(" · ", details);
    }

    [RelayCommand]
    private void Paste()
    {
        try
        {
            if (!Clipboard.ContainsText())
            {
                SetStatus(NoClipboardTextMessage, true);
                return;
            }

            IdsText = Clipboard.GetText();
            SetStatus("Id вставлены из буфера обмена.", false);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "LinkedElementFinder: буфер обмена недоступен.");
            SetStatus($"Не удалось прочитать буфер обмена: {exception.Message}", true);
        }
    }

    [RelayCommand]
    private void Clear()
    {
        IdsText = string.Empty;
        PickedElementMessage = string.Empty;
        SetStatus(string.Empty, false);
    }
}
