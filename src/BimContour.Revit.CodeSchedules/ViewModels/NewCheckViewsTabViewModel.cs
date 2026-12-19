using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;
using BimContour.Revit.CodeSchedules.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>One article row of the «Виды проверки» tab.</summary>
public sealed partial class SemanticCheckViewRowViewModel : ObservableObject
{
    public SemanticCheckViewRowViewModel(ReportPosition position)
    {
        Position = position ?? throw new ArgumentNullException(nameof(position));
        Code = position.Code;
        Article = position.Article;
        Group = position.Group;
        MethodText = ClassificationMethods.DisplayText(position.Classification.Method);
        CategoriesText = ClassificationRuleText.FormatNames(position.Classification.Categories, "по элементам");
        Status = "не создан";
        StatusDetail = string.Empty;
    }

    public ReportPosition Position { get; }

    public string Code { get; }

    public string Article { get; }

    public string Group { get; }

    public string MethodText { get; }

    public string CategoriesText { get; }

    [ObservableProperty] private string _status;
    [ObservableProperty] private string _statusDetail;
    [ObservableProperty] private string _viewName = string.Empty;
    [ObservableProperty] private string _elementCounts = string.Empty;

    public long? ViewId { get; set; }

    public string DocumentKey { get; set; } = string.Empty;
}

/// <summary>
///     The «Виды проверки» tab of the «Новые спецификации» page: every enabled article of the model
///     with a button that creates its 3D check view (only the article's elements visible, coloured
///     green/yellow/red by their fill status).
/// </summary>
public sealed partial class NewCheckViewsTabViewModel : NewSpecificationsTabViewModel
{
    private readonly SemanticModelService _modelService;
    private readonly SemanticCheckViewService _checkViews;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<NewCheckViewsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private SemanticCheckViewRowViewModel? _selectedRow;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isEnabled;

    public NewCheckViewsTabViewModel(
        SemanticModelService modelService,
        SemanticCheckViewService checkViews,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ILogger<NewCheckViewsTabViewModel> logger)
    {
        _modelService = modelService ?? throw new ArgumentNullException(nameof(modelService));
        _checkViews = checkViews ?? throw new ArgumentNullException(nameof(checkViews));
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Title => "Виды проверки";

    public override System.Windows.Media.ImageSource? Icon { get; } = PageIcons.Load("TabMain16.png");

    public BulkObservableCollection<SemanticCheckViewRowViewModel> Rows { get; } = new();

    public bool IsModelMissing => !IsEnabled;

    /// <inheritdoc />
    public override bool IsTabEnabled => IsEnabled;

    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
        IsEnabled = _modelService.HasModel;
        if (!IsEnabled) SetStatus("Загрузите семантическую модель на вкладке «Модель».", StatusMessageType.Info);
    }

    /// <summary>Rebuilds the article list after the model changed.</summary>
    public void OnModelChanged()
    {
        IsEnabled = _modelService.HasModel;
        var model = _modelService.Model;
        Rows.ReplaceAll(model is null
            ? Array.Empty<SemanticCheckViewRowViewModel>()
            : model.EnabledPositions.Select(position => new SemanticCheckViewRowViewModel(position)));
        SelectedRow = Rows.FirstOrDefault();
        SetStatus(
            IsEnabled
                ? "Выберите статью и создайте вид проверки."
                : "Загрузите семантическую модель на вкладке «Модель».",
            StatusMessageType.Info);
    }

    [RelayCommand(CanExecute = nameof(CanCreateView))]
    private void CreateView()
    {
        if (_uiApplication is null || SelectedRow is null) return;

        var uiApplication = _uiApplication;
        var row = SelectedRow;
        IsBusy = true;
        _progress.Show("Вид проверки по статье", uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document
                    ?? throw new InvalidOperationException("Нет активного документа.");

                var outcome = _checkViews.Create(document, row.Position);
                var uiDocument = uiApplication.ActiveUIDocument;
                if (outcome.Succeeded && outcome.ViewId is not null && uiDocument is not null)
                    _checkViews.Open(uiDocument, outcome.ViewId);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    if (outcome.Succeeded)
                    {
                        row.Status = "создан";
                        row.StatusDetail = $"элементов {outcome.Total}";
                        row.ViewName = outcome.ViewName;
                        row.ViewId = outcome.ViewId?.ToLong();
                        row.DocumentKey = DocumentIdentity.Key(document) ?? string.Empty;
                        row.ElementCounts =
                            $"полностью {outcome.Complete} · частично {outcome.Partial} · не заполнено {outcome.Empty}";
                    }
                    else
                    {
                        row.Status = "ошибка";
                        row.StatusDetail = outcome.Message;
                    }

                    SelectedRow = row;
                    SetStatus(
                        outcome.Succeeded ? $"Вид проверки «{outcome.ViewName}» создан." : outcome.Message,
                        outcome.Succeeded ? StatusMessageType.Info : StatusMessageType.Error);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "CodeSchedules: не удалось создать вид проверки по статье «{Position}».", row.Position.DisplayName);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    row.Status = "ошибка";
                    row.StatusDetail = exception.Message;
                    SetStatus("Не удалось создать вид проверки: " + exception.Message, StatusMessageType.Error);
                });
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanCreateView() => IsEnabled && !IsBusy && SelectedRow is not null;

    [RelayCommand(CanExecute = nameof(CanOpenView))]
    private void OpenView()
    {
        if (_uiApplication is null || SelectedRow?.ViewId is not { } viewId) return;

        var uiApplication = _uiApplication;
        var row = SelectedRow;
        _revit.Post(() =>
        {
            var document = DocumentLookup.Find(uiApplication, row.DocumentKey);
            var uiDocument = uiApplication.ActiveUIDocument;
            var success = document is not null && uiDocument is not null
                && _checkViews.Open(uiDocument, ElementIdCompat.From(viewId));

            _dispatcher.InvokeIfNeeded(() =>
                SetStatus(
                    success ? "Вид проверки открыт." : "Вид проверки не найден в открытом документе.",
                    success ? StatusMessageType.Info : StatusMessageType.Error));
        });
    }

    private bool CanOpenView() => SelectedRow?.ViewId is not null && !IsBusy;

    partial void OnSelectedRowChanged(SemanticCheckViewRowViewModel? value)
    {
        CreateViewCommand.NotifyCanExecuteChanged();
        OpenViewCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(IsModelMissing));
        OnPropertyChanged(nameof(IsTabEnabled));
        CreateViewCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        CreateViewCommand.NotifyCanExecuteChanged();
        OpenViewCommand.NotifyCanExecuteChanged();
    }
}
