using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     Represents the «Настройки» tab: global assignment behavior, the presets directory and the
///     configuration stored in the current document.
/// </summary>
public sealed partial class SettingsTabViewModel : StatusViewModelBase
{
    private readonly JsonSettingsStore<AppSettings> _settingsStore;
    private readonly DocumentSettingsStore _documentSettings;
    private readonly RevitTaskExecutor _revit;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    [ObservableProperty] private bool _overwriteExistingValues = true;
    [ObservableProperty] private bool _restoreOnOpen = true;
    [ObservableProperty] private ScopeOption _selectedDefaultScope = ScopeOption.All[0];
    [ObservableProperty] private string _defaultFilterToleranceText = "0.0001";
    [ObservableProperty] private string _presetsDirectory = string.Empty;
    [ObservableProperty] private string _savedConfigurationName = "—";

    public IReadOnlyList<ScopeOption> Scopes => ScopeOption.All;

    public SettingsTabViewModel(
        JsonSettingsStore<AppSettings> settingsStore,
        DocumentSettingsStore documentSettings,
        RevitTaskExecutor revit)
    {
        _settingsStore = settingsStore;
        _documentSettings = documentSettings;
        _revit = revit;
    }

    /// <summary>Loads the saved settings and the current document's stored configuration.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;
        LoadSettings();
        RefreshDocument();
    }

    [RelayCommand]
    private void Save()
    {
        if (!NumericTextParser.TryParseNumber(DefaultFilterToleranceText, out var tolerance, out _) || tolerance <= 0)
        {
            SetStatus("Допуск должен быть положительным числом.", StatusMessageType.Error);
            return;
        }

        var settings = _settingsStore.Load();
        settings.OverwriteExistingValues = OverwriteExistingValues;
        settings.RestoreOnOpen = RestoreOnOpen;
        settings.DefaultScope = SelectedDefaultScope.Value.ToString();
        settings.DefaultFilterTolerance = tolerance;
        settings.PresetsDirectory = PresetsDirectory;
        _settingsStore.Save(settings);

        // Both the settings and the presets tabs read the directory from the same store.
        PresetsDirectory = _settingsStore.Load().PresetsDirectory;
        SetStatus("Настройки сохранены.", StatusMessageType.Info);
    }

    [RelayCommand]
    private void Browse()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Выберите каталог хранения пресетов"
        };

        if (System.IO.Directory.Exists(PresetsDirectory))
            dialog.SelectedPath = PresetsDirectory;

        if (dialog.ShowDialog() == DialogResult.OK)
            PresetsDirectory = dialog.SelectedPath;
    }

    [RelayCommand]
    private void RefreshDocument()
    {
        if (_uiApplication is null) return;
        var uiApplication = _uiApplication;

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                var configuration = document is null ? null : _documentSettings.Load(document);
                _dispatcher.InvokeIfNeeded(() => SavedConfigurationName = configuration?.Name ?? "—");
            }
            catch (Exception exception)
            {
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus($"Не удалось прочитать конфигурацию документа: {exception.Message}", StatusMessageType.Error));
            }
        });
    }

    [RelayCommand]
    private void ClearDocument()
    {
        if (_uiApplication is null) return;
        var uiApplication = _uiApplication;

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null) return;

                using var transaction = new Transaction(document, "FilterAssigner: Очистить настройки документа");
                transaction.Start();
                _documentSettings.Clear(document);
                transaction.Commit();

                if (transaction.GetStatus() != TransactionStatus.Committed)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        "Не удалось очистить конфигурацию: транзакция откачена Revit.",
                        StatusMessageType.Error));
                    return;
                }

                _dispatcher.InvokeIfNeeded(() =>
                {
                    SavedConfigurationName = "—";
                    SetStatus("Сохранённая конфигурация очищена.", StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus($"Не удалось очистить конфигурацию: {exception.Message}", StatusMessageType.Error));
            }
        });
    }

    private void LoadSettings()
    {
        var settings = _settingsStore.Load();
        OverwriteExistingValues = settings.OverwriteExistingValues;
        RestoreOnOpen = settings.RestoreOnOpen;
        SelectedDefaultScope = ScopeOption.All.FirstOrDefault(option =>
            string.Equals(option.Value.ToString(), settings.DefaultScope, StringComparison.OrdinalIgnoreCase))
            ?? ScopeOption.All[0];
        DefaultFilterToleranceText = settings.DefaultFilterTolerance > 0
            ? settings.DefaultFilterTolerance.ToString(CultureInfo.InvariantCulture)
            : "0.0001";
        PresetsDirectory = string.IsNullOrWhiteSpace(settings.PresetsDirectory)
            ? AppSettings.DefaultPresetsDirectory
            : settings.PresetsDirectory;
    }
}
