using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>
///     Represents the data and commands of the plugin window: the three tab view models and the shared
///     instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private const int ResultsTabIndex = 1;

    private readonly ILogger<MainViewModel> _logger;
    private string? _documentKey;

    [ObservableProperty]
    private int _selectedTabIndex;

    /// <summary>Создаёт главную view model окна и связывает вкладки.</summary>
    public MainViewModel(
        MainTabViewModel mainTab,
        ResultsTabViewModel resultsTab,
        SettingsTabViewModel settingsTab,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        MainTab = mainTab;
        ResultsTab = resultsTab;
        SettingsTab = settingsTab;
        _logger = logger;

        // A successful operation switches the window to its results: the user came for the table.
        MainTab.RunCompleted += OnRunCompleted;
    }

    /// <summary>The «Главное» tab: all five pipeline steps.</summary>
    public MainTabViewModel MainTab { get; }

    /// <summary>The «Результаты» tab.</summary>
    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>The «Настройки» tab.</summary>
    public SettingsTabViewModel SettingsTab { get; }

    /// <summary>Привязывает окно к активному документу и перечитывает данные вкладок.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        var document = uiApplication.ActiveUIDocument?.Document;
        var documentKey = DocumentIdentity.Key(document);

        // Rows of the previous model must not be shown over another document: their element ids
        // mean nothing there and "Select in model" would silently point at foreign elements.
        if (_documentKey is not null && !string.Equals(_documentKey, documentKey, StringComparison.Ordinal))
            ResultsTab.Clear();
        _documentKey = documentKey;

        ResultsTab.Attach(uiApplication);
        MainTab.Initialize(uiApplication);
        SettingsTab.Initialize();
        _logger.LogInformation("Cutoff window initialised.");
    }

    private void OnRunCompleted() => SelectedTabIndex = ResultsTabIndex;
}
