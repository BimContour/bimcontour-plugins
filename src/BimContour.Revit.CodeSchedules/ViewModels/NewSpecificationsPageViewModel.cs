using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;
using BimContour.Revit.CodeSchedules.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     The «Новые спецификации» page: the model loader, the article matrix, the live
///     specification tabs and the check views. It owns the page's tab list, restores the
///     specifications remembered for the document and refreshes the active specification after
///     Revit document changes.
/// </summary>
public sealed partial class NewSpecificationsPageViewModel : ObservableObject
{
    private readonly SemanticModelService _modelService;
    private readonly SpecificationStore _specificationStore;
    private readonly SemanticModelMatcher _matcher;
    private readonly SemanticCheckViewService _checkViews;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<NewSpecificationsPageViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _refreshTimer;

    private UIApplication? _uiApplication;
    private string _documentKey = string.Empty;
    private bool _initialized;
    private bool _restoring;
    private bool _specificationsLoaded;

    [ObservableProperty] private NewSpecificationsTabViewModel? _selectedTab;

    public NewSpecificationsPageViewModel(
        SemanticModelService modelService,
        SpecificationStore specificationStore,
        SemanticModelTabViewModel semanticModel,
        ArticleMatrixTabViewModel matrix,
        NewCheckViewsTabViewModel checkViews,
        SemanticModelMatcher matcher,
        SemanticCheckViewService checkViewsService,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ILoggerFactory loggerFactory,
        ILogger<NewSpecificationsPageViewModel> logger)
    {
        _modelService = modelService ?? throw new ArgumentNullException(nameof(modelService));
        _specificationStore = specificationStore ?? throw new ArgumentNullException(nameof(specificationStore));
        SemanticModel = semanticModel ?? throw new ArgumentNullException(nameof(semanticModel));
        Matrix = matrix ?? throw new ArgumentNullException(nameof(matrix));
        CheckViews = checkViews ?? throw new ArgumentNullException(nameof(checkViews));
        _matcher = matcher ?? throw new ArgumentNullException(nameof(matcher));
        _checkViews = checkViewsService ?? throw new ArgumentNullException(nameof(checkViewsService));
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        Tabs = new ObservableCollection<NewSpecificationsTabViewModel>
        {
            SemanticModel,
            Matrix,
            CheckViews
        };
        SelectedTab = SemanticModel;

        _refreshTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(700)
        };
        _refreshTimer.Tick += OnRefreshTimerTick;

        Matrix.SpecificationRequested += OnSpecificationRequested;
    }

    public string Title => "Новые спецификации";

    public System.Windows.Media.ImageSource? Icon { get; } = PageIcons.Load("TabValues16.png");

    public ObservableCollection<NewSpecificationsTabViewModel> Tabs { get; }

    public SemanticModelTabViewModel SemanticModel { get; }

    public ArticleMatrixTabViewModel Matrix { get; }

    public NewCheckViewsTabViewModel CheckViews { get; }

    /// <summary>Binds the page to the application and starts tracking the document.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        if (_initialized) return;

        _initialized = true;
        _uiApplication = uiApplication;
        _documentKey = DocumentIdentity.Key(uiApplication.ActiveUIDocument?.Document) ?? string.Empty;

        Matrix.Initialize(uiApplication);
        CheckViews.Initialize(uiApplication);

        _modelService.ModelChanged += OnModelChanged;
        uiApplication.Application.DocumentChanged += OnDocumentChanged;
        uiApplication.ViewActivated += OnViewActivated;

        // The model tab restores the remembered file; when it loads synchronously, the page's
        // ModelChanged handler restores the specifications right after.
        SemanticModel.Initialize();
    }

    /// <summary>Stops listening to Revit events; called when the plugin shuts down.</summary>
    public void Detach()
    {
        _refreshTimer.Stop();
        _refreshTimer.Tick -= OnRefreshTimerTick;
        Matrix.SpecificationRequested -= OnSpecificationRequested;

        if (!_initialized) return;

        _initialized = false;
        _modelService.ModelChanged -= OnModelChanged;

        if (_uiApplication is { } uiApplication)
        {
            uiApplication.Application.DocumentChanged -= OnDocumentChanged;
            uiApplication.ViewActivated -= OnViewActivated;
        }
    }

    /// <summary>Opens (or focuses) the live specification tab of a report position.</summary>
    public void CreateSpecification(ReportPosition position)
    {
        if (position is null) return;

        var existing = FindSpecificationTab(position.Code);
        if (existing is not null)
        {
            SelectedTab = existing;
            return;
        }

        var tab = CreateTab(position, DateTime.Now);
        Tabs.Insert(Math.Max(0, Tabs.IndexOf(CheckViews)), tab);
        SelectedTab = tab;
        PersistSpecifications();
    }

    [RelayCommand]
    private void CloseTab(NewSpecificationsTabViewModel? tab)
    {
        if (tab is null || !tab.IsClosable) return;

        var index = Tabs.IndexOf(tab);
        if (index < 0) return;

        Tabs.RemoveAt(index);
        SelectedTab = Tabs.Count == 0
            ? null
            : Tabs[Math.Min(index, Tabs.Count - 1)];

        PersistSpecifications();
    }

    partial void OnSelectedTabChanged(NewSpecificationsTabViewModel? value)
    {
        switch (value)
        {
            case ArticleSpecificationTabViewModel specification:
                specification.OnActivated();
                break;

            case ArticleMatrixTabViewModel matrix:
                matrix.OnActivated();
                break;
        }
    }

    private ArticleSpecificationTabViewModel? FindSpecificationTab(string code) =>
        Tabs.OfType<ArticleSpecificationTabViewModel>()
            .FirstOrDefault(tab => string.Equals(tab.Position.Code, code, StringComparison.Ordinal));

    private ArticleSpecificationTabViewModel CreateTab(ReportPosition position, DateTime createdAt)
    {
        return new ArticleSpecificationTabViewModel(
            position,
            _documentKey,
            createdAt,
            _uiApplication ?? throw new InvalidOperationException("Плагин не привязан к Revit."),
            _matcher,
            _checkViews,
            _revit,
            _progress,
            _loggerFactory.CreateLogger<ArticleSpecificationTabViewModel>());
    }

    private void OnSpecificationRequested(object? sender, ReportPosition position) => CreateSpecification(position);

    private void OnModelChanged(object? sender, EventArgs args)
    {
        Matrix.OnModelChanged();
        CheckViews.OnModelChanged();
        SyncSpecificationsWithModel();
    }

    /// <summary>
    ///     Re-maps the open specification tabs to the new model and restores the specifications
    ///     remembered for the document. Tabs whose article disappeared from the model are closed.
    /// </summary>
    private void SyncSpecificationsWithModel()
    {
        var model = _modelService.Model;
        if (model is null) return;

        _restoring = true;
        try
        {
            foreach (var tab in Tabs.OfType<ArticleSpecificationTabViewModel>().ToList())
            {
                var position = model.FindPosition(tab.Position.Code);
                if (position is null)
                {
                    Tabs.Remove(tab);
                    if (ReferenceEquals(SelectedTab, tab)) SelectedTab = SemanticModel;
                    continue;
                }

                tab.UpdatePosition(position);
            }

            foreach (var saved in _specificationStore.Load(_documentKey))
            {
                if (FindSpecificationTab(saved.Code) is not null) continue;

                var position = model.FindPosition(saved.Code);
                if (position is null) continue;

                Tabs.Insert(Math.Max(0, Tabs.IndexOf(CheckViews)), CreateTab(position, saved.CreatedAt));
            }

            SelectedTab ??= SemanticModel;
        }
        finally
        {
            _restoring = false;
        }

        // The store was read for this document: from now on the open tabs are the source of truth
        // and may be persisted (including an intentional empty list after closing all tabs).
        _specificationsLoaded = true;
        PersistSpecifications();
    }

    private void PersistSpecifications()
    {
        if (_restoring || !_specificationsLoaded || string.IsNullOrWhiteSpace(_documentKey)) return;

        try
        {
            var specifications = Tabs
                .OfType<ArticleSpecificationTabViewModel>()
                .Select(tab => new SavedSpecification
                {
                    Code = tab.Position.Code,
                    Article = tab.Position.Article,
                    CreatedAt = tab.CreatedAt
                })
                .ToList();

            _specificationStore.Save(_documentKey, specifications);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "CodeSchedules: не удалось сохранить список спецификаций документа.");
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs args)
    {
        try
        {
            var key = DocumentIdentity.Key(args.GetDocument());
            if (!string.Equals(key, _documentKey, StringComparison.Ordinal)) return;

            _dispatcher.BeginInvoke(() =>
            {
                if (!_initialized) return;
                _refreshTimer.Stop();
                _refreshTimer.Start();
            });
        }
        catch (Exception)
        {
            // Event args of a closing document can no longer be read; the next change starts a
            // fresh debounce.
        }
    }

    private void OnRefreshTimerTick(object? sender, EventArgs args)
    {
        _refreshTimer.Stop();
        if (!_initialized) return;

        foreach (var specification in Tabs.OfType<ArticleSpecificationTabViewModel>())
            specification.MarkStale();

        Matrix.MarkStale();

        if (SelectedTab is ArticleSpecificationTabViewModel active) active.Refresh();
    }

    private void OnViewActivated(object? sender, ViewActivatedEventArgs args)
    {
        try
        {
            var key = DocumentIdentity.Key(args.Document) ?? string.Empty;
            if (string.Equals(key, _documentKey, StringComparison.Ordinal)) return;

            _dispatcher.BeginInvoke(() => SwitchDocument(key));
        }
        catch (Exception)
        {
            // The activation event fires on every view switch; a stale document wrapper must not
            // break the page.
        }
    }

    private void SwitchDocument(string key)
    {
        if (string.Equals(key, _documentKey, StringComparison.Ordinal)) return;

        PersistSpecifications();
        if (SelectedTab is ArticleSpecificationTabViewModel) SelectedTab = SemanticModel;
        foreach (var tab in Tabs.OfType<ArticleSpecificationTabViewModel>().ToList())
            Tabs.Remove(tab);

        _documentKey = key;
        _specificationsLoaded = false;
        Matrix.MarkStale();
        if (string.IsNullOrWhiteSpace(key))
        {
            SelectedTab = SemanticModel;
            return;
        }

        SyncSpecificationsWithModel();
    }
}
