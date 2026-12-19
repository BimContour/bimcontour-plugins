using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using BimContour.Revit.WallByFace.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     Represents the data and commands of the plugin window: the setup, results, contour and presets
///     tab view models and the shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private const int SetupTabIndex = 0;
    private const int ResultsTabIndex = 1;
    private const int PresetsTabIndex = 3;

    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<MainViewModel> _logger;
    private string? _documentKey;

    [ObservableProperty]
    private int _selectedTabIndex;

    /// <summary>Creates the main view model and wires the tabs together.</summary>
    public MainViewModel(
        SetupTabViewModel setupTab,
        ResultsTabViewModel resultsTab,
        PresetsTabViewModel presetsTab,
        ContourTabViewModel contourTab,
        RevitTaskExecutor revit,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        SetupTab = setupTab;
        ResultsTab = resultsTab;
        PresetsTab = presetsTab;
        ContourTab = contourTab;
        _revit = revit;
        _logger = logger;

        // A successful build switches the window to its results: the user came for the table. The
        // contour tab writes into the same results tab and switches it the same way.
        SetupTab.RunCompleted += OnRunCompleted;
        ContourTab.RunCompleted += OnRunCompleted;
        PresetsTab.PresetLoaded += OnPresetLoaded;
    }

    /// <summary>The «Настройка» tab.</summary>
    public SetupTabViewModel SetupTab { get; }

    /// <summary>The «Результаты» tab.</summary>
    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>The «Пресеты» tab.</summary>
    public PresetsTabViewModel PresetsTab { get; }

    /// <summary>The «Контур стен» tab: the offset wall contour built from a closed wall contour.</summary>
    public ContourTabViewModel ContourTab { get; }

    /// <summary>The UI application of the last window open.</summary>
    public UIApplication? AttachedUiApplication { get; private set; }

    /// <summary>
    ///     Binds the window to the active document: loads the filter catalogs and the settings, and
    ///     clears the results of a document the window is no longer looking at.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        AttachedUiApplication = uiApplication;
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null) return;

        var documentKey = DocumentIdentity.Key(document);
        if (_documentKey is not null && !string.Equals(_documentKey, documentKey, StringComparison.Ordinal))
            ResultsTab.Clear();
        _documentKey = documentKey;

        ResultsTab.Attach(uiApplication);
        var settings = LoadSettings();
        SetupTab.Initialize(uiApplication, settings);
        ContourTab.Initialize(uiApplication, settings);
        PresetsTab.Initialize();
    }

    /// <summary>The live setup parameters as plugin settings. The window geometry is saved by itself.</summary>
    public AppSettings CollectSettings()
    {
        var settings = LoadSettings();
        SetupTab.ApplyTo(settings);
        ContourTab.ApplyTo(settings);
        return settings;
    }

    private void OnRunCompleted(string documentKey)
    {
        _documentKey = documentKey;
        SelectedTabIndex = ResultsTabIndex;
    }

    private void OnPresetLoaded() => SelectedTabIndex = SetupTabIndex;
    private AppSettings LoadSettings()
    {
        try
        {
            return Host.GetService<JsonSettingsStore<AppSettings>>().Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "WallByFace: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
