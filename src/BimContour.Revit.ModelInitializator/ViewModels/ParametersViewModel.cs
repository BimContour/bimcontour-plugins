using System.ComponentModel;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Tables;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Represents the data and commands of the parameters tab. Orchestrates the ФОП file editor,
///     the document synchronization and the parameters table, and forwards their public surface to
///     the view.
/// </summary>
public sealed partial class ParametersViewModel : ObservableObject
{
    private readonly ParametersTableViewModel _table;
    private readonly SharedParameterFileEditor _fileEditor;
    private readonly SharedParameterDocumentSync _sync;

    private Document? _document;

    [ObservableProperty]
    private string _sharedParameterFilePath = string.Empty;

    public ParametersViewModel(
        JsonSettingsStore<AppSettings> settings,
        SharedParameterService sharedParameters,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        NotificationService notify,
        SharedParameterDialogService dialog,
        ILogger<ParametersViewModel> logger)
    {
        _table = new ParametersTableViewModel(settings, notify);
        _sync = new SharedParameterDocumentSync(
            sharedParameters,
            revit,
            progress,
            notify,
            settings,
            _table,
            logger,
            () => SharedParameterFilePath,
            () => _document);
        _fileEditor = new SharedParameterFileEditor(
            settings,
            notify,
            dialog,
            logger,
            () => _table.AllItems,
            () => _table.SelectedItems,
            () => SharedParameterFilePath,
            value => SharedParameterFilePath = value,
            Refresh,
            () => _sync.LastReadSucceeded);

        _sharedParameterFilePath = settings.Load().SharedParameterFilePath;
        _table.PropertyChanged += (_, args) =>
        {
            OnPropertyChanged(args.PropertyName);
            OnPropertyChanged(nameof(CanSaveFop));
        };
    }

    public ICollectionView Items => _table.Items;

    /// <summary>
    ///     The groups a parameter can be placed under in the element properties.
    /// </summary>
    public IReadOnlyList<ParameterGroupOption> TargetGroupOptions => _table.TargetGroupOptions;

    /// <summary>
    ///     The data types selectable in the table's data type column.
    /// </summary>
    public IReadOnlyList<string> DataTypeChoices => _table.DataTypeChoices;

    public int ItemCount => _table.ItemCount;

    public bool HasSelection => _table.HasSelection;

    public bool IsDirty => _table.IsDirty;

    /// <summary>
    ///     Whether «Сохранить ФОП» can write the file: the file was read successfully, so a rewrite
    ///     loses nothing, or the table has unsaved edits. A freshly read ФОП with a wrong encoding
    ///     must be re-savable without edits — that rewrite is how the encoding gets fixed.
    /// </summary>
    public bool CanSaveFop => _table.IsDirty || _sync.LastReadSucceeded;

    public string NameSortIndicator => _table.NameSortIndicator;

    public string DataTypeSortIndicator => _table.DataTypeSortIndicator;

    public string GroupSortIndicator => _table.GroupSortIndicator;

    public string BindingKindSortIndicator => _table.BindingKindSortIndicator;

    public string DescriptionSortIndicator => _table.DescriptionSortIndicator;

    public string StatusSortIndicator => _table.StatusSortIndicator;

    public IRelayCommand BrowseCommand => _fileEditor.BrowseCommand;

    public IRelayCommand CreateCommand => _fileEditor.CreateCommand;

    public IRelayCommand AddCommand => _fileEditor.AddCommand;

    public IRelayCommand SaveFopCommand => _fileEditor.SaveFopCommand;

    public IRelayCommand DeleteFromFopCommand => _fileEditor.DeleteFromFopCommand;

    /// <summary>
    ///     Reloads the table; the read result gates «Сохранить ФОП», so its state is re-published.
    /// </summary>
    [RelayCommand]
    private void Refresh()
    {
        _sync.Refresh();
        OnPropertyChanged(nameof(CanSaveFop));
    }

    public IRelayCommand LoadCommand => _sync.LoadCommand;

    public IRelayCommand DeleteCommand => _sync.DeleteCommand;

    public IRelayCommand SortCommand => _table.SortCommand;

    public IRelayCommand ShowStatusDetailsCommand => _table.ShowStatusDetailsCommand;

    /// <summary>
    ///     Binds the view model to the active document and reloads the parameters.
    /// </summary>
    public void Initialize(Document document)
    {
        _document = document;
        Refresh();
    }

    /// <summary>
    ///     Selects or clears the selection on every visible row.
    /// </summary>
    public void SelectAll(bool select) => _table.SelectAll(select);

    /// <summary>
    ///     Wires the table's shared header filters; the visible row counter follows them.
    /// </summary>
    public void AttachTableFilter(TableFilterController controller) => _table.AttachTableFilter(controller);
}
