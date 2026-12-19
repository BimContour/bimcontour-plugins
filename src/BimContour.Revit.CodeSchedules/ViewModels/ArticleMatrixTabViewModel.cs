using System;
using System.Collections.Generic;
using System.Linq;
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

/// <summary>One category cell of the article matrix.</summary>
public sealed class ArticleMatrixCell
{
    public ArticleMatrixCell(string category, int count)
    {
        Category = category ?? string.Empty;
        Count = count;
    }

    public string Category { get; }

    public int Count { get; }

    /// <summary>The cell text: the element count, or an em dash when the category has none.</summary>
    public string DisplayText => Count == 0 ? "—" : Count.ToString();
}

/// <summary>One article row of the matrix: its counts per category column.</summary>
public sealed class ArticleMatrixRowViewModel
{
    public ArticleMatrixRowViewModel(PositionMatchCount match, IReadOnlyList<string> categories)
    {
        Match = match ?? throw new ArgumentNullException(nameof(match));
        Position = match.Position;
        Code = Position.Code;
        Article = Position.Article;
        Group = Position.Group;
        MethodText = ClassificationMethods.DisplayText(Position.Classification.Method);
        Total = match.Total;
        Cells = categories
            .Select(category => new ArticleMatrixCell(category,
                match.CategoryCounts.TryGetValue(category, out var count) ? count : 0))
            .ToList();
        ToolTip = Position.DisplayName + Environment.NewLine
            + (match.Warnings.Count == 0 ? Position.PathText : string.Join(Environment.NewLine, match.Warnings));
    }

    public PositionMatchCount Match { get; }

    public ReportPosition Position { get; }

    public string Code { get; }

    public string Article { get; }

    public string Group { get; }

    public string MethodText { get; }

    public int Total { get; }

    public string TotalText => Total.ToString();

    public IReadOnlyList<ArticleMatrixCell> Cells { get; }

    public string ToolTip { get; }

    public bool HasElements => Total > 0;
}

/// <summary>
///     The «Матрица статей» tab: the enabled report positions against the categories of the current
///     document. Only categories with at least one matched element become columns; selecting a row
///     and pressing «Создать спецификацию» opens the article's live specification tab.
/// </summary>
public sealed partial class ArticleMatrixTabViewModel : NewSpecificationsTabViewModel
{
    private readonly SemanticModelService _modelService;
    private readonly SemanticModelMatcher _matcher;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<ArticleMatrixTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private IReadOnlyList<string> _categoryNames = Array.Empty<string>();

    [ObservableProperty] private ArticleMatrixRowViewModel? _selectedRow;
    [ObservableProperty] private bool _isEnabled;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isStale;
    [ObservableProperty] private string _summaryText = string.Empty;

    public ArticleMatrixTabViewModel(
        SemanticModelService modelService,
        SemanticModelMatcher matcher,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ILogger<ArticleMatrixTabViewModel> logger)
    {
        _modelService = modelService ?? throw new ArgumentNullException(nameof(modelService));
        _matcher = matcher ?? throw new ArgumentNullException(nameof(matcher));
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Raised when a row asks to open a specification for its article.</summary>
    public event EventHandler<ReportPosition>? SpecificationRequested;

    /// <summary>Raised after the category columns changed, so the view rebuilds its grid.</summary>
    public event EventHandler? ColumnsChanged;

    public override string Title => "Матрица статей";

    public override System.Windows.Media.ImageSource? Icon { get; } = PageIcons.Load("TabCategories16.png");

    public BulkObservableCollection<ArticleMatrixRowViewModel> Rows { get; } = new();

    public IReadOnlyList<string> CategoryNames => _categoryNames;

    public bool IsModelMissing => !IsEnabled;

    /// <inheritdoc />
    public override bool IsTabEnabled => IsEnabled;

    public bool HasRows => Rows.Count > 0;

    /// <summary>Binds the tab to the active Revit application; the document is read on refresh.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
        IsEnabled = _modelService.HasModel;
        if (!IsEnabled)
            SetStatus("Загрузите семантическую модель на вкладке «Модель».", StatusMessageType.Info);
        else
            IsStale = true;
    }

    /// <summary>Called when the page's model changed: the old matrix is no longer valid.</summary>
    public void OnModelChanged()
    {
        IsEnabled = _modelService.HasModel;
        Rows.ReplaceAll(Array.Empty<ArticleMatrixRowViewModel>());
        SetCategories(Array.Empty<string>());
        IsStale = IsEnabled;
        SummaryText = string.Empty;
        SetStatus(
            IsEnabled
                ? "Нажмите «Обновить», чтобы сопоставить статьи с моделью."
                : "Загрузите семантическую модель на вкладке «Модель».",
            StatusMessageType.Info);
    }

    /// <summary>Called when the user switches to this tab.</summary>
    public void OnActivated()
    {
        if (IsEnabled && IsStale && !IsBusy) Refresh();
    }

    /// <summary>Marks the matrix as outdated after a document change.</summary>
    public void MarkStale()
    {
        if (IsEnabled && Rows.Count > 0)
        {
            IsStale = true;
            SetStatus("Модель изменилась — нажмите «Обновить».", StatusMessageType.Info);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private void Refresh()
    {
        if (_uiApplication is null) return;

        var uiApplication = _uiApplication;
        var model = _modelService.Model;
        if (model is null) return;

        IsBusy = true;
        _progress.Show("Сопоставление статей", uiApplication.MainWindowHandle);

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document
                    ?? throw new InvalidOperationException("Нет активного документа.");

                var result = _matcher.MatchModel(document, model, _progress.Report);
                _dispatcher.InvokeIfNeeded(() => Apply(result));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "CodeSchedules: не удалось сопоставить статьи семантической модели.");
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus("Не удалось сопоставить статьи: " + exception.Message, StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanRefresh() => IsEnabled && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCreateSpecification))]
    private void CreateSpecification()
    {
        if (SelectedRow is null) return;
        SpecificationRequested?.Invoke(this, SelectedRow.Position);
    }

    private bool CanCreateSpecification() => IsEnabled && SelectedRow is not null;

    partial void OnSelectedRowChanged(ArticleMatrixRowViewModel? value)
        => CreateSpecificationCommand.NotifyCanExecuteChanged();

    partial void OnIsEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(IsModelMissing));
        OnPropertyChanged(nameof(IsTabEnabled));
        RefreshCommand.NotifyCanExecuteChanged();
        CreateSpecificationCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        RefreshCommand.NotifyCanExecuteChanged();
        CreateSpecificationCommand.NotifyCanExecuteChanged();
    }

    private void Apply(ModelMatchResult result)
    {
        SetCategories(result.CategoryNames);
        Rows.ReplaceAll(result.Positions.Select(match => new ArticleMatrixRowViewModel(match, _categoryNames)));

        var matched = result.MatchedPositions;
        var totalElements = result.Positions.Sum(position => position.Total);
        SummaryText =
            $"Статей с элементами: {matched} из {result.Positions.Count} · элементов: {totalElements} · категорий: {result.CategoryNames.Count}";
        IsStale = false;
        OnPropertyChanged(nameof(HasRows));
        SelectedRow = Rows.FirstOrDefault();
        SetStatus(
            result.Warnings.Count == 0
                ? "Матрица построена."
                : $"Матрица построена; предупреждений: {result.Warnings.Count}.",
            result.Warnings.Count == 0 ? StatusMessageType.Info : StatusMessageType.Error);
    }

    private void SetCategories(IReadOnlyList<string> categories)
    {
        var changed = !_categoryNames.SequenceEqual(categories, StringComparer.OrdinalIgnoreCase);
        _categoryNames = categories;
        OnPropertyChanged(nameof(CategoryNames));
        if (changed) ColumnsChanged?.Invoke(this, EventArgs.Empty);
    }
}
