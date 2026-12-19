using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Cutoff.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>
///     Вкладка «Результаты»: общая таблица строк последних операций (высоты помещений, объёмы,
///     внутренняя и внешняя отсечки) и действия над элементами модели.
/// </summary>
public sealed partial class ResultsTabViewModel : ObservableObject
{
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<ResultsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private string? _documentKey;
    private IReadOnlyList<ResultRowViewModel> _selectedRows = Array.Empty<ResultRowViewModel>();

    /// <summary>Создаёт вкладку результатов.</summary>
    public ResultsTabViewModel(RevitTaskExecutor revit, ILogger<ResultsTabViewModel> logger)
    {
        _revit = revit;
        _logger = logger;
    }

    /// <summary>
    ///     Строки таблицы результатов. Заменяются одной пачкой: операции возвращают тысячи строк
    ///     (помещения, отрезки отсечек), и цикл Clear+Add дал бы уведомление на каждую строку.
    /// </summary>
    public BulkObservableCollection<ResultRowViewModel> Rows { get; } = new();

    /// <summary>Сводка последней операции.</summary>
    [ObservableProperty]
    private string _summaryText = string.Empty;

    /// <summary>Пуста ли таблица (для наложения-заглушки).</summary>
    [ObservableProperty]
    private bool _isEmpty = true;

    /// <summary>Идёт ли длительная операция.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Строка состояния под таблицей.</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>Сообщает ли строка состояния об ошибке.</summary>
    [ObservableProperty]
    private bool _isError;

    /// <summary>Привязывает вкладку к UI-приложению окна.</summary>
    public void Attach(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
    }

    /// <summary>Заменяет строки таблицы результатом завершённой операции.</summary>
    public void ShowRows(IReadOnlyList<ResultRowViewModel> rows, string summaryText, string? documentKey)
    {
        _documentKey = documentKey;
        _selectedRows = Array.Empty<ResultRowViewModel>();

        Rows.ReplaceAll(rows);

        SummaryText = summaryText;
        IsEmpty = Rows.Count == 0;
        StatusMessage = Rows.Count == 0 ? "Ничего не найдено." : string.Empty;
        IsError = false;
    }

    /// <summary>
    ///     Запоминает выделенные в таблице строки: «Выделить в модели» и «Копировать Id» работают
    ///     с ними, а не со всей таблицей.
    /// </summary>
    /// <param name="rows">Выделенные строки (пусто — выделения нет).</param>
    public void SetSelectedRows(IEnumerable<ResultRowViewModel> rows)
        => _selectedRows = rows?.ToList() ?? new List<ResultRowViewModel>();

    /// <summary>Очищает таблицу, например при открытии другого документа.</summary>
    public void Clear()
    {
        _documentKey = null;
        _selectedRows = Array.Empty<ResultRowViewModel>();
        Rows.ReplaceAll(Array.Empty<ResultRowViewModel>());
        SummaryText = string.Empty;
        StatusMessage = string.Empty;
        IsError = false;
        IsEmpty = true;
    }

    /// <summary>Выделяет в модели элементы выделенных строк таблицы.</summary>
    [RelayCommand]
    private void SelectElements()
    {
        if (_selectedRows.Count == 0)
        {
            StatusMessage = "Выберите строку в таблице результатов — выделять в модели нечего.";
            IsError = true;
            return;
        }

        var ids = CollectElementIds(_selectedRows);
        if (ids.Count == 0)
        {
            StatusMessage = "В выделенной строке нет элементов модели (например, это примечание или план).";
            IsError = true;
            return;
        }

        SelectInModel(ids);
    }

    /// <summary>Копирует Id выделенных строк в буфер обмена (без выделения — все Id таблицы).</summary>
    [RelayCommand]
    private void CopyIds()
    {
        var ids = _selectedRows.Count > 0 ? CollectElementIds(_selectedRows) : CollectElementIds(Rows);
        var text = string.Join(", ", ids);
        try
        {
            Clipboard.SetText(text);
            StatusMessage = string.IsNullOrEmpty(text) ? "Id в таблице нет." : "Id скопированы в буфер.";
            IsError = false;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Cutoff: не удалось скопировать Id.");
            StatusMessage = exception.Message;
            IsError = true;
        }
    }

    /// <summary>
    ///     Все id элементов модели из указанных строк: у строки-этажа операции построения их
    ///     может быть несколько (все созданные на этаже экземпляры).
    /// </summary>
    private static List<long> CollectElementIds(IEnumerable<ResultRowViewModel> rows)
        => rows.SelectMany(row => row.ElementIds).Where(id => id > 0).Distinct().ToList();

    private void SelectInModel(IReadOnlyList<long> ids)
    {
        if (ids.Count == 0)
        {
            StatusMessage = "Нечего выделять: в таблице нет элементов модели.";
            IsError = true;
            return;
        }

        if (ids.Count > CutoffDefaults.MaxSelectInRevitCount)
        {
            StatusMessage = $"Слишком много элементов для выделения ({ids.Count}); лимит {CutoffDefaults.MaxSelectInRevitCount}.";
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
                var uiDocument = uiApplication.ActiveUIDocument;
                var document = uiDocument?.Document;
                if (document is null || uiDocument is null) return;

                if (expectedKey is not null
                    && !string.Equals(DocumentIdentity.Key(document), expectedKey, StringComparison.Ordinal))
                {
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        StatusMessage = "Документ изменился: выполните операцию заново.";
                        IsError = true;
                    });
                    return;
                }

                var elementIds = new List<ElementId>();
                foreach (var id in ids)
                {
                    if (ElementIdCompat.TryCreate(id, out var elementId) && elementId is not null) elementIds.Add(elementId);
                }

                uiDocument.Selection.SetElementIds(elementIds);
                if (elementIds.Count > 0) uiDocument.ShowElements(elementIds);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    StatusMessage = $"Выделено {elementIds.Count} элементов.";
                    IsError = false;
                });
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Cutoff: не удалось выделить элементы в модели.");
                _dispatcher.InvokeIfNeeded(() =>
                {
                    StatusMessage = exception.Message;
                    IsError = true;
                });
            }
        });
    }
}
