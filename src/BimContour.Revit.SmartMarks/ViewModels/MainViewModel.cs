using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SmartMarks.ViewModels;

/// <summary>
///     Represents the data and commands of the plugin window: the «Расстановка» and «Результаты» tab
///     view models and the shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private const int ResultsTabIndex = 1;

    private readonly DocumentIdentityTracker _resultsDocument = new();
    private readonly ILogger<MainViewModel> _logger;

    [ObservableProperty] private int _selectedTabIndex;

    /// <summary>Creates the main view model.</summary>
    public MainViewModel(
        PlaceTabViewModel placeTab,
        ResultsTabViewModel resultsTab,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        PlaceTab = placeTab ?? throw new ArgumentNullException(nameof(placeTab));
        ResultsTab = resultsTab ?? throw new ArgumentNullException(nameof(resultsTab));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // A run produces rows for its source document; the tracker must follow, so the next window
        // open does not mistake those rows for another document's and reset them. The user came for
        // the table, so a finished run switches the window to it.
        PlaceTab.RunCompleted += () =>
        {
            _resultsDocument.Remember(ResultsTab.SourceDocumentKey);
            SelectedTabIndex = ResultsTabIndex;
        };
    }

    /// <summary>The «Расстановка» tab.</summary>
    public PlaceTabViewModel PlaceTab { get; }

    /// <summary>The «Результаты» tab.</summary>
    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>
    ///     Binds the window to the active document: attaches the selection to the current UI application,
    ///     clears the results of a document the window is no longer looking at and reloads the fields from
    ///     the stored settings.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        var document = uiApplication.ActiveUIDocument?.Document;

        ResultsTab.Attach(uiApplication);

        if (_resultsDocument.HasChanged(document)) ResultsTab.Reset();

        PlaceTab.Initialize(uiApplication, LoadSettings());
    }

    private AppSettings LoadSettings()
    {
        try
        {
            return Host.GetService<JsonSettingsStore<AppSettings>>().Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "SmartMarks: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
