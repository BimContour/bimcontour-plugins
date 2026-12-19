using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.MullionMerge.ViewModels;

/// <summary>Main window view model: the «Запуск» and «Результаты» tabs.</summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private const int ResultsTabIndex = 1;
    private readonly ILogger<MainViewModel> _logger;
    private string _resultsDocumentKey = string.Empty;

    [ObservableProperty] private int _selectedTabIndex;

    public MainViewModel(
        SetupTabViewModel setupTab,
        ResultsTabViewModel resultsTab,
        SettingsTabViewModel settingsTab,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        SetupTab = setupTab;
        ResultsTab = resultsTab;
        SettingsTab = settingsTab;
        _logger = logger;
        SetupTab.RunCompleted += () =>
        {
            _resultsDocumentKey = ResultsTab.SourceDocumentKey;
            SelectedTabIndex = ResultsTabIndex;
        };
    }

    public SetupTabViewModel SetupTab { get; }
    public ResultsTabViewModel ResultsTab { get; }
    public SettingsTabViewModel SettingsTab { get; }

    public void Initialize(UIApplication uiApplication)
    {
        var document = uiApplication.ActiveUIDocument?.Document;
        var documentKey = document is null ? string.Empty : DocumentIdentity.Key(document) ?? string.Empty;
        if (!string.Equals(_resultsDocumentKey, documentKey, StringComparison.Ordinal))
        {
            ResultsTab.Reset();
            _resultsDocumentKey = documentKey;
        }

        var settings = LoadSettings();
        SetupTab.Initialize(uiApplication, settings);
        SettingsTab.Initialize(uiApplication, settings);
    }

    private AppSettings LoadSettings()
    {
        try
        {
            var store = Host.GetService<JsonSettingsStore<AppSettings>>();
            var settings = store.Load() ?? new AppSettings();
            if (settings.SettingsVersion < AppSettings.CurrentSettingsVersion)
            {
                settings.EnsureCurrentVersion();
                try
                {
                    store.Save(settings);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "MullionMerge: не удалось сохранить миграцию настроек.");
                }
            }
            return settings;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "MullionMerge: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }
}
