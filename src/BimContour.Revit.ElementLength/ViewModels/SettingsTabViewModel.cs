using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.ElementLength.Core.Definitions;
using BimContour.Revit.ElementLength.Services;
using BimContour.Revit.ElementLength.Views;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementLength.ViewModels;

/// <summary>
///     Represents the «Настройки» tab: the mass parameter and the included categories (default
///     «Каркас несущий»). On every open the stored per-document settings are restored into the
///     form; the tab is the shared source of state the «Группы» tab derives its work from.
/// </summary>
public sealed partial class SettingsTabViewModel : StatusViewModelBase
{
    /// <summary>The mass parameter the documentation fills — present in the KM template.</summary>
    public const string DefaultMassParameterName = "Demo_Масса погонного метра";

    private readonly ElementGeometryService _catalog;
    private readonly JsonSettingsStore<AppSettings> _settingsStore;
    private readonly ILogger<SettingsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    [ObservableProperty] private string _targetParameterName = string.Empty;

    public ObservableCollection<string> AvailableParameters { get; } = new();

    public ObservableCollection<IncludedCategoryOptionViewModel> IncludedCategories { get; } = new();

    /// <summary>The summary shown next to the picker button: how many categories are included.</summary>
    public string IncludedCategoriesSummary => $"Выбрано категорий: {IncludedCategories.Count(category => category.IsIncluded)}";

    public SettingsTabViewModel(
        ElementGeometryService catalog,
        JsonSettingsStore<AppSettings> settingsStore,
        ILogger<SettingsTabViewModel> logger)
    {
        _catalog = catalog;
        _settingsStore = settingsStore;
        _logger = logger;
    }

    [RelayCommand]
    private void EditCategories()
    {
        if (IncludedCategories.Count == 0)
        {
            SetStatus("Категории ещё загружаются.", StatusMessageType.Error);
            return;
        }

        var selected = IncludedCategories.Where(category => category.IsIncluded)
            .Select(category => category.Id)
            .ToList();
        var picked = CategoriesDialog.Pick(FindOwnerWindow(), "Включаемые категории", IncludedCategories, selected);
        var pickedSet = new HashSet<long>(picked);

        foreach (var category in IncludedCategories)
            category.IsIncluded = pickedSet.Contains(category.Id);

        OnPropertyChanged(nameof(IncludedCategoriesSummary));
    }

    /// <summary>
    ///     Binds the tab to the active document. Runs synchronously inside the command's API context:
    ///     loads the stored settings (unless restore-on-open is off), lists the document's parameter
    ///     names and model categories and merges them into the form, so the window opens already
    ///     filled. Returns the stored settings, or <see langword="null" /> when there are none.
    /// </summary>
    public ElementLengthSettings? Initialize(UIApplication uiApplication)
    {
        if (uiApplication.ActiveUIDocument is null)
        {
            _dispatcher.InvokeIfNeeded(() =>
            {
                // Do not leave the previous document's lists behind.
                AvailableParameters.Clear();
                IncludedCategories.Clear();
                TargetParameterName = string.Empty;
                OnPropertyChanged(nameof(IncludedCategoriesSummary));
                SetStatus("Откройте документ, чтобы сгруппировать элементы по сечению.", StatusMessageType.Error);
            });
            return null;
        }

        try
        {
            var document = uiApplication.ActiveUIDocument.Document;
            var stored = _settingsStore.Load().RestoreOnOpen
                ? new ElementLengthSettingsStore(document).Load()
                : null;
            var parameterNames = _catalog.ListParameterNames(document);
            var categories = _catalog.ListCandidateCategories(document);
            var storedIncludedIds = new HashSet<long>(stored?.IncludedCategoryIds ?? Array.Empty<long>());
            var defaultIncludedIds = new HashSet<long>(_catalog.ListDefaultIncludedCategoryIds(document));

            _dispatcher.InvokeIfNeeded(() =>
            {
                AvailableParameters.Clear();
                foreach (var name in parameterNames) AvailableParameters.Add(name);

                TargetParameterName = stored?.MassParameterName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(TargetParameterName) && AvailableParameters.Contains(DefaultMassParameterName))
                    TargetParameterName = DefaultMassParameterName;

                IncludedCategories.Clear();
                foreach (var category in categories)
                {
                    // The stored selection is authoritative once it exists: an unchecked default
                    // («Каркас несущий») must stay unchecked. The defaults apply only when the
                    // document has no stored selection yet.
                    var isIncluded = storedIncludedIds.Count > 0
                        ? storedIncludedIds.Contains(category.Id)
                        : defaultIncludedIds.Contains(category.Id);
                    IncludedCategories.Add(new IncludedCategoryOptionViewModel(category.Id, category.Name, isIncluded));
                }

                OnPropertyChanged(nameof(IncludedCategoriesSummary));
                SetStatus(string.Empty, StatusMessageType.Info);
            });

            return stored;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to load element length settings.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось загрузить настройки: {exception.Message}", StatusMessageType.Error));
            return null;
        }
    }

    /// <summary>
    ///     The error text when the form cannot produce a grouping run, or <see langword="null" />
    ///     when the settings are complete. Call on the UI thread.
    /// </summary>
    public string? Validate()
    {
        if (IncludedCategories.All(category => !category.IsIncluded))
            return "Отметьте хотя бы одну включаемую категорию на вкладке «Настройки».";

        return null;
    }

    /// <summary>
    ///     The form's live state as portable settings, with the given mass assignments. Call on the
    ///     UI thread.
    /// </summary>
    public ElementLengthSettings ToSettings(IReadOnlyList<GroupMassAssignment> massAssignments)
    {
        return new ElementLengthSettings(
            TargetParameterName.Trim(),
            IncludedCategories.Where(category => category.IsIncluded).Select(category => category.Id).ToList(),
            massAssignments);
    }

    /// <summary>
    ///     Finds the window to own a modal dialog: the plugin window the focused control belongs to,
    ///     or the active WPF window as a fallback.
    /// </summary>
    private static Window? FindOwnerWindow()
    {
        if (Keyboard.FocusedElement is DependencyObject focused)
        {
            var window = Window.GetWindow(focused);
            if (window is not null) return window;
        }

        return Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive);
    }
}
