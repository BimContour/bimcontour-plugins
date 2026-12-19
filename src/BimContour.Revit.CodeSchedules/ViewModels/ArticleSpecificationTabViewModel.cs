using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Threading;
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

/// <summary>One parameter cell of a live specification row.</summary>
public sealed class SpecificationCellViewModel
{
    public SpecificationCellViewModel(EvaluatedElementParameter parameter)
    {
        Name = parameter?.Name ?? string.Empty;
        DisplayText = string.IsNullOrWhiteSpace(parameter?.DisplayValue) ? "—" : parameter!.DisplayValue;
        IsFilled = parameter?.IsFilled == true;
        Exists = parameter?.Exists == true;
        ToolTip = IsFilled
            ? parameter?.DisplayValue ?? string.Empty
            : Exists ? "Параметр не заполнен" : "Параметр отсутствует у элемента или его типа";
    }

    public string Name { get; }

    public string DisplayText { get; }

    public bool IsFilled { get; }

    public bool Exists { get; }

    public string ToolTip { get; }
}

/// <summary>
///     One row of a live specification: the element, its parameter values aligned with the
///     specification columns, and the fill status used by the status column.
/// </summary>
public sealed class SpecificationRowViewModel
{
    private static readonly Brush CompleteBrush = Frozen(46, 160, 67);
    private static readonly Brush PartialBrush = Frozen(255, 193, 7);
    private static readonly Brush EmptyBrush = Frozen(220, 53, 69);
    private static readonly Brush NeutralBrush = Frozen(128, 128, 128);

    public SpecificationRowViewModel(EvaluatedElement element, IReadOnlyList<string> columns)
    {
        Element = element ?? throw new ArgumentNullException(nameof(element));
        Category = element.Category;
        FamilyAndType = element.FamilyAndType;
        Name = element.Name;
        ElementId = element.ElementId;
        Cells = element.Values.Select(value => new SpecificationCellViewModel(value)).ToList();
        Status = element.Status;
        StatusText = StatusTextOf(element);
        StatusBrush = element.Status switch
        {
            ElementFillStatus.Complete => CompleteBrush,
            ElementFillStatus.Partial => PartialBrush,
            ElementFillStatus.Empty => EmptyBrush,
            _ => NeutralBrush
        };
        StatusDetail = element.MissingParameters.Count == 0
            ? "Все обязательные параметры заполнены."
            : "Не заполнены: " + string.Join(", ", element.MissingParameters);
        ToolTip = StatusDetail;
        _ = columns;
    }

    public EvaluatedElement Element { get; }

    public string Category { get; }

    public string FamilyAndType { get; }

    public string Name { get; }

    public long ElementId { get; }

    public IReadOnlyList<SpecificationCellViewModel> Cells { get; }

    public ElementFillStatus Status { get; }

    public string StatusText { get; }

    public Brush StatusBrush { get; }

    public string StatusDetail { get; }

    public string ToolTip { get; }

    private static string StatusTextOf(EvaluatedElement element) => element.Status switch
    {
        ElementFillStatus.Complete => "Заполнено",
        ElementFillStatus.Partial => $"Частично ({element.FilledCount}/{element.RequiredCount})",
        ElementFillStatus.Empty => "Не заполнено",
        _ => "Нет требований"
    };

    private static Brush Frozen(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}

/// <summary>
///     The live specification tab of one report position. It is not a Revit schedule: the table
///     lives in the plugin, shows the element values of the article's required parameters, marks
///     every element as filled/partial/empty and refreshes itself after Revit document changes. The
///     tab is remembered per document, so reopening the document restores it.
/// </summary>
public sealed partial class ArticleSpecificationTabViewModel : NewSpecificationsTabViewModel
{
    private readonly SemanticModelMatcher _matcher;
    private readonly SemanticCheckViewService _checkViews;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<ArticleSpecificationTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly UIApplication _uiApplication;

    private IReadOnlyList<string> _columns;
    private PositionEvaluation? _lastEvaluation;
    private bool _refreshQueued;

    [ObservableProperty] private ReportPosition _position;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isStale = true;
    [ObservableProperty] private SpecificationRowViewModel? _selectedRow;
    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private string _lastRefreshedText = "Ещё не обновлялась";

    public ArticleSpecificationTabViewModel(
        ReportPosition position,
        string documentKey,
        DateTime createdAt,
        UIApplication uiApplication,
        SemanticModelMatcher matcher,
        SemanticCheckViewService checkViews,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ILogger<ArticleSpecificationTabViewModel> logger)
    {
        Position = position ?? throw new ArgumentNullException(nameof(position));
        DocumentKey = documentKey ?? string.Empty;
        CreatedAt = createdAt;
        _uiApplication = uiApplication ?? throw new ArgumentNullException(nameof(uiApplication));
        _matcher = matcher ?? throw new ArgumentNullException(nameof(matcher));
        _checkViews = checkViews ?? throw new ArgumentNullException(nameof(checkViews));
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _columns = position.Parameters.EffectiveColumns;
    }

    /// <summary>Raised when the position's columns changed, so the view rebuilds the grid.</summary>
    public event EventHandler? ColumnsChanged;

    public string DocumentKey { get; }

    public DateTime CreatedAt { get; }

    public override bool IsClosable => true;

    public override System.Windows.Media.ImageSource? Icon { get; } = PageIcons.Load("TabValues16.png");

    /// <summary>The tab title: the code and a shortened article text.</summary>
    public override string Title => Shorten(Position.DisplayName, 42);

    /// <summary>The specification columns: the position's ordered parameters.</summary>
    public IReadOnlyList<string> Columns => _columns;

    public BulkObservableCollection<SpecificationRowViewModel> Rows { get; } = new();

    public bool IsEmpty => Rows.Count == 0;

    public int CompleteCount { get; private set; }

    public int PartialCount { get; private set; }

    public int EmptyCount { get; private set; }

    public int NoRequirementsCount { get; private set; }

    /// <summary>Refreshes the specification from the document it belongs to.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    public void Refresh()
    {
        if (_refreshQueued || IsBusy) return;

        var document = DocumentLookup.Find(_uiApplication, DocumentKey);
        if (document is null)
        {
            SetStatus("Документ этой спецификации не открыт.", StatusMessageType.Error);
            return;
        }

        _refreshQueued = true;
        IsBusy = true;
        var position = Position;
        _revit.Post(() =>
        {
            try
            {
                var evaluation = _matcher.MatchPosition(document, position);
                _dispatcher.InvokeIfNeeded(() => Apply(evaluation));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "CodeSchedules: не удалось обновить спецификацию «{Position}».", position.DisplayName);
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Не удалось обновить спецификацию: " + exception.Message, StatusMessageType.Error));
            }
            finally
            {
                _refreshQueued = false;
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanRefresh() => !IsBusy;

    /// <summary>Called when the user switches to this tab.</summary>
    public void OnActivated()
    {
        if (IsStale || Rows.Count == 0) Refresh();
    }

    /// <summary>Marks the specification as outdated after a document change.</summary>
    public void MarkStale()
    {
        if (IsBusy) return;

        IsStale = true;
        SetStatus("Модель изменилась — спецификация обновится автоматически.", StatusMessageType.Info);
    }

    /// <summary>Rebinds the tab to the article after the semantic model was reloaded.</summary>
    public void UpdatePosition(ReportPosition position)
    {
        if (position is null) return;

        Position = position;
        OnPropertyChanged(nameof(Title));
        if (!Columns.SequenceEqual(position.Parameters.EffectiveColumns, StringComparer.Ordinal))
        {
            _columns = position.Parameters.EffectiveColumns;
            OnPropertyChanged(nameof(Columns));
            Rows.ReplaceAll(Array.Empty<SpecificationRowViewModel>());
            OnPropertyChanged(nameof(IsEmpty));
            ColumnsChanged?.Invoke(this, EventArgs.Empty);
        }

        IsStale = true;
        SetStatus("Статья изменилась в модели — обновите спецификацию.", StatusMessageType.Info);
    }

    /// <summary>Creates (or refreshes) the 3D check view of this specification.</summary>
    [RelayCommand(CanExecute = nameof(CanCreateCheckView))]
    private void CreateCheckView()
    {
        var document = DocumentLookup.Find(_uiApplication, DocumentKey);
        if (document is null)
        {
            SetStatus("Документ этой спецификации не открыт.", StatusMessageType.Error);
            return;
        }

        var evaluation = IsStale ? null : _lastEvaluation;
        var position = Position;
        _progress.Show("Вид проверки по статье", _uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                var outcome = _checkViews.Create(document, position, evaluation);
                var uiDocument = FindUiDocument(document);
                if (outcome.Succeeded && outcome.ViewId is not null && uiDocument is not null)
                    _checkViews.Open(uiDocument, outcome.ViewId);

                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus(
                        outcome.Succeeded
                            ? $"Вид проверки «{outcome.ViewName}» создан: элементов {outcome.Total}, полностью {outcome.Complete}, частично {outcome.Partial}, не заполнено {outcome.Empty}."
                            : outcome.Message,
                        outcome.Succeeded ? StatusMessageType.Info : StatusMessageType.Error));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "CodeSchedules: не удалось создать вид проверки по статье «{Position}».", position.DisplayName);
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Не удалось создать вид проверки: " + exception.Message, StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
            }
        });
    }

    private bool CanCreateCheckView() => !IsBusy;

    partial void OnIsBusyChanged(bool value) => CreateCheckViewCommand.NotifyCanExecuteChanged();

    private UIDocument? FindUiDocument(Autodesk.Revit.DB.Document document)
    {
        var active = _uiApplication.ActiveUIDocument;
        if (active is null) return null;

        // Document wrappers are not reference-stable between API contexts; compare their identity
        // keys instead.
        return string.Equals(
            DocumentIdentity.Key(active.Document),
            DocumentIdentity.Key(document),
            StringComparison.Ordinal)
            ? active
            : null;
    }

    private void Apply(PositionEvaluation evaluation)
    {
        _lastEvaluation = evaluation;

        var columns = Position.Parameters.EffectiveColumns;
        var columnsChanged = !Columns.SequenceEqual(columns, StringComparer.Ordinal);
        if (columnsChanged)
        {
            _columns = columns;
            OnPropertyChanged(nameof(Columns));
        }

        Rows.ReplaceAll(evaluation.Elements.Select(element => new SpecificationRowViewModel(element, columns)));
        OnPropertyChanged(nameof(IsEmpty));
        SelectedRow = Rows.FirstOrDefault();
        CompleteCount = evaluation.CompleteCount;
        PartialCount = evaluation.PartialCount;
        EmptyCount = evaluation.EmptyCount;
        NoRequirementsCount = evaluation.NoRequirementsCount;

        SummaryText = $"Элементов: {evaluation.Total} · заполнено: {CompleteCount} · частично: {PartialCount} · не заполнено: {EmptyCount}";
        if (NoRequirementsCount > 0) SummaryText += $" · без требований: {NoRequirementsCount}";
        LastRefreshedText = "Обновлено: " + DateTime.Now.ToString("HH:mm:ss");
        IsStale = false;

        if (columnsChanged) ColumnsChanged?.Invoke(this, EventArgs.Empty);

        SetStatus(
            evaluation.Warnings.Count == 0
                ? $"Спецификация обновлена: элементов {evaluation.Total}."
                : $"Спецификация обновлена; предупреждений: {evaluation.Warnings.Count}.",
            evaluation.Warnings.Count == 0 ? StatusMessageType.Info : StatusMessageType.Error);
    }

    private static string Shorten(string text, int length) =>
        text.Length <= length ? text : text.Substring(0, Math.Max(1, length - 1)) + "…";
}
