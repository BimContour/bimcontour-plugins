using System;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartContour.Core.Results;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartContour.ViewModels;

/// <summary>
///     Represents the data and commands of the plugin window: the «Построение», «Размеры» and
///     «Результаты» tab view models and the shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private const int ResultsTabIndex = 2;

    private readonly DocumentIdentityTracker _resultsDocument = new();
    private readonly ILogger<MainViewModel> _logger;

    [ObservableProperty] private int _selectedTabIndex;

    public MainViewModel(
        BuildTabViewModel buildTab,
        DimensionsTabViewModel dimensionsTab,
        ResultsTabViewModel resultsTab,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        BuildTab = buildTab;
        DimensionsTab = dimensionsTab;
        ResultsTab = resultsTab;
        _logger = logger;

        // A run produces rows for its source document; the tracker must follow, so the next window
        // open does not mistake those rows for another document's and reset them. The user came for
        // the table, so a finished run switches the window to it.
        BuildTab.RunCompleted += () =>
        {
            _resultsDocument.Remember(ResultsTab.SourceDocumentKey);
            SelectedTabIndex = ResultsTabIndex;
        };
    }

    /// <summary>The «Построение» tab.</summary>
    public BuildTabViewModel BuildTab { get; }

    /// <summary>The «Размеры» tab.</summary>
    public DimensionsTabViewModel DimensionsTab { get; }

    /// <summary>The «Результаты» tab.</summary>
    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>
    ///     Binds the window to the active document: attaches the selection to the current UI
    ///     application, clears the results of a document the window is no longer looking at and
    ///     reloads the setup fields from the stored settings.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        var document = uiApplication.ActiveUIDocument?.Document;

        ResultsTab.Attach(uiApplication);

        // Results belong to the document that produced them: another document starts with an empty
        // table and cleared filters, while reopening the window keeps the last run visible.
        if (_resultsDocument.HasChanged(document)) ResultsTab.Reset();

        var settings = LoadSettings();
        BuildTab.Initialize(uiApplication, settings);
        DimensionsTab.Initialize(uiApplication, settings);
    }

    private AppSettings LoadSettings()
    {
        try
        {
            return Host.GetService<JsonSettingsStore<AppSettings>>().Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "SmartContour: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
