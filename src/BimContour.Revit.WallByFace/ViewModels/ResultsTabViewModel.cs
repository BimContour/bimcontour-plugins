using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     The «Результаты» tab: the rows of the last scan or build and the actions over the source
///     elements and the created walls or profiles.
/// </summary>
public sealed partial class ResultsTabViewModel : ObservableObject
{
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<ResultsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private string? _documentKey;

    /// <summary>Creates the results tab.</summary>
    public ResultsTabViewModel(RevitTaskExecutor revit, ILogger<ResultsTabViewModel> logger)
    {
        _revit = revit;
        _logger = logger;
    }

    /// <summary>The result rows.</summary>
    public ObservableCollection<ResultRowViewModel> Rows { get; } = new();

    /// <summary>The one-line summary of the last run.</summary>
    [ObservableProperty]
    private string _summaryText = string.Empty;

    /// <summary>Whether the table is empty, so its overlay is shown.</summary>
    [ObservableProperty]
    private bool _isEmpty = true;

    /// <summary>Whether a long operation is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>The status line under the table.</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>Whether the status line reports an error.</summary>
    [ObservableProperty]
    private bool _isError;

    /// <summary>Binds the tab to the UI application of the window.</summary>
    public void Attach(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
    }

    /// <summary>Replaces the rows with the rows of a finished scan or build.</summary>
    public void ShowRows(IReadOnlyList<BuildRow> rows, string summaryText, string? documentKey)
    {
        _documentKey = documentKey;

        Rows.Clear();
        foreach (var row in rows) Rows.Add(new ResultRowViewModel(row));

        SummaryText = summaryText;
        IsEmpty = Rows.Count == 0;
        StatusMessage = Rows.Count == 0 ? "Ничего не найдено: уточните фильтр." : string.Empty;
        IsError = false;
    }

    /// <summary>Clears the table, e.g. when another document is opened.</summary>
    public void Clear()
    {
        _documentKey = null;
        Rows.Clear();
        SummaryText = string.Empty;
        StatusMessage = string.Empty;
        IsError = false;
        IsEmpty = true;
    }

    /// <summary>Selects the source elements of the rows in the model.</summary>
    [RelayCommand]
    private void SelectSources()
    {
        var ids = Rows.Select(row => row.ElementId).Where(id => id > 0).ToList();
        SelectInModel(ids, "исходных элементов");
    }

    /// <summary>Selects the walls or profiles created by the run.</summary>
    [RelayCommand]
    private void SelectCreated()
    {
        var ids = Rows.SelectMany(row => row.Row.CreatedIds).Where(id => id > 0).Distinct().ToList();
        SelectInModel(ids, "созданных элементов");
    }

    /// <summary>Copies the created element ids to the clipboard.</summary>
    [RelayCommand]
    private void CopyCreatedIds()
    {
        var text = string.Join(", ", Rows.SelectMany(row => row.Row.CreatedIds));
        try
        {
            Clipboard.SetText(text);
            StatusMessage = string.IsNullOrEmpty(text) ? "Созданных элементов нет." : "Id созданных элементов скопированы в буфер.";
            IsError = false;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "WallByFace: не удалось скопировать id созданных элементов.");
            StatusMessage = exception.Message;
            IsError = true;
        }
    }

    private void SelectInModel(IReadOnlyList<long> ids, string what)
    {
        if (ids.Count == 0)
        {
            StatusMessage = $"Нечего выделять: {what} нет.";
            IsError = true;
            return;
        }

        if (ids.Count > WallByFaceConstants.MaxSelectInRevitCount)
        {
            StatusMessage = $"Слишком много элементов для выделения ({ids.Count}); лимит {WallByFaceConstants.MaxSelectInRevitCount}.";
            IsError = true;
            return;
        }

        var uiApplication = _uiApplication;
        var expectedKey = _documentKey;
        if (uiApplication is null) return;

        _revit.Post(() =>
        {
            try
            {
                var uidocument = uiApplication.ActiveUIDocument;
                var document = uidocument?.Document;
                if (document is null || uidocument is null) return;

                if (expectedKey is not null
                    && !string.Equals(DocumentIdentity.Key(document), expectedKey, StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        StatusMessage = "Документ изменился: сначала выполните поиск заново.";
                        IsError = true;
                    });
                    return;
                }

                var elementIds = new List<ElementId>();
                foreach (var id in ids)
                {
                    if (ElementIdCompat.TryCreate(id, out var elementId) && elementId is not null) elementIds.Add(elementId);
                }

                uidocument.Selection.SetElementIds(elementIds);
                if (elementIds.Count > 0) uidocument.ShowElements(elementIds);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    StatusMessage = $"Выделено {elementIds.Count} {what}.";
                    IsError = false;
                });
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "WallByFace: не удалось выделить элементы в модели.");
                _dispatcher.InvokeIfNeeded(() =>
                {
                    StatusMessage = exception.Message;
                    IsError = true;
                });
            }
        });
    }
}
