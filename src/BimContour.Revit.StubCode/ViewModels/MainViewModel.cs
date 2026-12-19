using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.StubCode.ViewModels;

/// <summary>
///     Represents the data and commands of the plugin window: the «Настройка» and «Результаты» tab view
///     models and the shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>The tab index of the «Результаты» tab in <see cref="Views.MainView" />'s tab control.</summary>
    private const int ResultsTabIndex = 1;

    private readonly DocumentIdentityTracker _resultsDocument = new();
    private readonly ILogger<MainViewModel> _logger;

    [ObservableProperty] private int _selectedTabIndex;

    /// <summary>Creates the main view model and wires the tabs together.</summary>
    public MainViewModel(
        SetupTabViewModel setupTab,
        ResultsTabViewModel resultsTab,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        SetupTab = setupTab;
        ResultsTab = resultsTab;
        _logger = logger;

        // A run produces rows for its source document; the tracker must follow, so the next window
        // open does not mistake those rows for another document's and reset them. The user came for
        // the table, so a finished run switches the window to it.
        SetupTab.RunCompleted += () =>
        {
            _resultsDocument.Remember(ResultsTab.SourceDocumentKey);
            SelectedTabIndex = ResultsTabIndex;
        };
    }

    /// <summary>The «Настройка» tab.</summary>
    public SetupTabViewModel SetupTab { get; }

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

        // The selection command needs the current UI application; the rows themselves survive an
        // ordinary reopen and are cleared only when the document actually changes below.
        ResultsTab.Attach(uiApplication);

        // Results belong to the document that produced them: another document starts with an empty
        // table and cleared filters, while reopening the window keeps the last run visible.
        if (_resultsDocument.HasChanged(document)) ResultsTab.Reset();

        // No unsaved edits live in the setup fields, so every open re-reads the settings: a change
        // made in another window instance is picked up on the next open.
        SetupTab.Initialize(uiApplication, LoadSettings());
    }

    private AppSettings LoadSettings()
    {
        try
        {
            return Host.GetService<JsonSettingsStore<AppSettings>>().Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "StubCode: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
