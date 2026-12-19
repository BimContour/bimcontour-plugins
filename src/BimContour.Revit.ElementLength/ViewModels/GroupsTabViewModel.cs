using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.ElementLength.Core.Definitions;
using BimContour.Revit.ElementLength.Core.Sections;
using BimContour.Revit.ElementLength.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementLength.ViewModels;

/// <summary>
///     Represents the «Группы» tab: the section groups table and the actions over it —
///     «Сгруппировать» (rebuilds the groups from the model), «Показать в 3D», «Объединить группы»
///     and «Записать» (writes the entered masses into the type parameter). The rows are replaced
///     wholesale with one Reset notification; the actions run on the Revit thread. The commands are
///     split across partial files by action: grouping (this file), selection, merge and write.
/// </summary>
public sealed partial class GroupsTabViewModel : StatusViewModelBase
{
    /// <summary>
    ///     The largest selection that is applied to Revit in one call. A group can hold tens of
    ///     thousands of elements; SetElementIds/ShowElements on such a set blocks the UI for
    ///     minutes and the zoom-to-fit can take Revit down natively.
    /// </summary>
    private const int MaxSelectInRevitCount = 10_000;

    private readonly RevitTaskExecutor _revit;
    private readonly SectionGroupingService _grouping;
    private readonly MassAssignmentService _mass;
    private readonly SettingsTabViewModel _settings;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<GroupsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;
    private IReadOnlyList<SectionGroupRowViewModel> _selectedRows = Array.Empty<SectionGroupRowViewModel>();
    private IReadOnlyDictionary<long, string> _typeNamesByElementId = new Dictionary<long, string>();
    private string? _documentKey;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private string _totalByLengthText = string.Empty;
    [ObservableProperty] private string _totalByDensityText = string.Empty;
    [ObservableProperty] private string _flaggedGroupsText = string.Empty;

    public GroupsTabViewModel(
        RevitTaskExecutor revit,
        SectionGroupingService grouping,
        MassAssignmentService mass,
        SettingsTabViewModel settings,
        ProgressWindowService progress,
        ILogger<GroupsTabViewModel> logger)
    {
        _revit = revit;
        _grouping = grouping;
        _mass = mass;
        _settings = settings;
        _progress = progress;
        _logger = logger;
    }

    /// <summary>Every group of the last run, before filtering.</summary>
    public BulkObservableCollection<SectionGroupRowViewModel> Groups { get; } = new();

    /// <summary>The view bound to the table.</summary>
    public ICollectionView Rows => CollectionViewSource.GetDefaultView(Groups);

    partial void OnIsBusyChanged(bool value)
    {
        GroupCommand.NotifyCanExecuteChanged();
        FillCalculatedMassCommand.NotifyCanExecuteChanged();
        WriteMassCommand.NotifyCanExecuteChanged();
    }

    partial void OnHasSelectionChanged(bool value)
    {
        ShowIn3DCommand.NotifyCanExecuteChanged();
        MergeGroupsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Keeps the UI application the selection command runs against; called on every window open.</summary>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Clears the rows; called when the active document changes.
    /// </summary>
    public void Reset()
    {
        _documentKey = null;
        _typeNamesByElementId = new Dictionary<long, string>();
        Groups.ReplaceAll(Array.Empty<SectionGroupRowViewModel>());
        FillCalculatedMassCommand.NotifyCanExecuteChanged();
        RefreshTotal();
        RefreshHealth();
        SetStatus("Нажмите «Сгруппировать», чтобы построить группы по геометрии сечений.", StatusMessageType.Info);
    }

    /// <summary>
    ///     Applies the masses and densities stored in the document to the matching group rows — the
    ///     values survive a window reopen and a regrouping, because the key identifies the geometry,
    ///     not the run. Call on the UI thread.
    /// </summary>
    public void ApplyStoredAssignments(IReadOnlyList<GroupMassAssignment>? assignments)
    {
        if (assignments is null || assignments.Count == 0) return;

        var byKey = assignments.ToDictionary(assignment => assignment.GroupKey);
        foreach (var row in Groups)
        {
            if (!byKey.TryGetValue(row.Group.Key.ToString(), out var stored)) continue;

            row.ApplyStored(stored);
        }
    }

    /// <summary>Recomputes the «Итого» lines: the sums of every group's mass in both variants.</summary>
    private void RefreshTotal()
    {
        TotalByLengthText = Groups.Count > 0
            ? $"Итого по п.м.: {(Groups.Sum(row => row.Group.MassByLengthKg) / 1000.0).ToString("N2", CultureInfo.InvariantCulture)} т"
            : string.Empty;
        TotalByDensityText = Groups.Count > 0
            ? $"Итого по плотности: {(Groups.Sum(row => row.Group.TotalMassKg) / 1000.0).ToString("N2", CultureInfo.InvariantCulture)} т"
            : string.Empty;
    }

    /// <summary>
    ///     Re-runs the section health check over the rows and returns the number of flagged groups.
    ///     Called after grouping, a merge and every density/mass edit, because each check reads
    ///     those editable values.
    /// </summary>
    private int RefreshHealth()
    {
        var checks = SectionHealthCheck.CheckAll(Groups.Select(row => row.Group).ToList());
        var flagged = 0;

        for (var index = 0; index < Groups.Count; index++)
        {
            var result = checks[index];
            Groups[index].ApplyHealth(result);
            if (result.Status != SectionHealthStatus.Ok) flagged++;
        }

        FlaggedGroupsText = flagged > 0
            ? $"Подозрительных групп: {flagged}"
            : string.Empty;
        return flagged;
    }

    /// <summary>
    ///     Creates a table row and keeps the «Итого» lines in sync with its density and mass edits.
    /// </summary>
    private SectionGroupRowViewModel CreateRow(
        SectionGroup group,
        IReadOnlyDictionary<string, GroupMassAssignment>? previousAssignments)
    {
        var row = new SectionGroupRowViewModel(group, _typeNamesByElementId, previousAssignments);
        row.PropertyChanged += OnRowPropertyChanged;
        return row;
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(SectionGroupRowViewModel.DensityText)
            || eventArgs.PropertyName == nameof(SectionGroupRowViewModel.MassText))
        {
            RefreshTotal();
            RefreshHealth();
        }
    }

    /// <summary>
    ///     Fills the empty mass inputs of all rows with the calculated reference mass (area ×
    ///     7850 kg/m³). The user then only clears the rows that must not be written and presses
    ///     «Записать»; values entered by hand are left untouched.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanFillCalculatedMass))]
    private void FillCalculatedMass()
    {
        var filled = 0;
        foreach (var row in Groups)
        {
            if (!string.IsNullOrWhiteSpace(row.MassText)) continue;

            row.FillWithCalculatedMass();
            filled++;
        }

        SetStatus(
            filled > 0
                ? $"Расчётная масса подставлена в {filled} строк."
                : "Все строки уже заполнены — расчётная масса не подставлена.",
            StatusMessageType.Info);
    }

    private bool CanFillCalculatedMass() => !IsBusy && Groups.Count > 0;

    /// <summary>
    ///     Rebuilds the groups from the model: extracts the geometry of every candidate element,
    ///     computes the section signatures and groups them by the tolerance key. The run happens on
    ///     the Revit thread behind the progress window; the entered masses are carried over by key.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Group()
    {
        if (_uiApplication is null) return;

        var validation = _settings.Validate();
        if (validation is not null)
        {
            SetStatus(validation, StatusMessageType.Error);
            return;
        }

        var previousAssignments = CollectAssignmentsByKey();
        var settings = _settings.ToSettings(previousAssignments.Values.ToList());

        var uiApplication = _uiApplication;
        IsBusy = true;
        _progress.Show("Группировка по сечению", uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы сгруппировать элементы.", StatusMessageType.Error));
                    return;
                }

                var run = _grouping.Run(document, settings, _progress.Report);
                SaveSettings(document, settings);

                _dispatcher.InvokeIfNeeded(() =>
                {
                    _documentKey = DocumentIdentity.Key(document);
                    _typeNamesByElementId = run.TypeNamesByElementId;
                    ClearSelection();
                    Groups.ReplaceAll(run.Groups
                        .Select(group => CreateRow(group, previousAssignments)));
                    FillCalculatedMassCommand.NotifyCanExecuteChanged();
                    RefreshTotal();
                    var flagged = RefreshHealth();

                    SetStatus(FormatGroupingSummary(run, flagged), run.NoGeometryCount > 0 ? StatusMessageType.Error : StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to group elements by section.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось сгруппировать: {exception.Message}", StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    private bool CanRun() => !IsBusy;

    private bool IsSourceDocument(Document document) =>
        _documentKey is not null && string.Equals(_documentKey, DocumentIdentity.Key(document), StringComparison.Ordinal);

    private static string FormatGroupingSummary(SectionGroupingRun run, int flaggedGroups)
    {
        var message = $"Элементов: {run.ElementCount}, групп: {run.Groups.Count}";
        if (flaggedGroups > 0)
            message += $", проверьте: {flaggedGroups}";
        if (run.NoGeometryCount > 0)
            message += $", без геометрии: {run.NoGeometryCount}";

        return message + ".";
    }

    /// <summary>
    ///     Stores the settings in the document inside a small transaction, so the category selection
    ///     and the parameter name survive even when no mass is ever written. A storage failure must
    ///     not fail the grouping run.
    /// </summary>
    private void SaveSettings(Document document, ElementLengthSettings settings)
    {
        try
        {
            using var transaction = new Transaction(document, "ElementLength: Сохранить настройки группировки");
            transaction.Start();
            new ElementLengthSettingsStore(document).Save(settings);
            transaction.Commit();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementLength: не удалось сохранить настройки в документе.");
        }
    }
}
