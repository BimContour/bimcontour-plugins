using System.ComponentModel;
using System.Linq;
using System.Windows.Data;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Tables;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Represents the «Источники» tab: the documents the last calculation was made from — the active
///     document and its loaded links — with their element and level counts, the snapshot warnings and
///     the empty state shown before the first run.
/// </summary>
public sealed partial class TepSourcesTabViewModel : ObservableObject
{
    private const string NoRunMessage =
        "Расчёт ещё не выполнялся: документы расчёта появятся после нажатия «Рассчитать» на вкладке «Расчёт».";

    private const string NoResultMessage = "В расчёте не было документов.";
    private const string NoMatchesMessage = "Ничего не найдено по заданным фильтрам.";

    private TableFilterController? _tableFilter;
    private bool _hasRun;

    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private string _emptyMessage = NoRunMessage;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private bool _hasWarnings;

    /// <summary>Creates the tab view model.</summary>
    public TepSourcesTabViewModel()
    {
        Rows = CollectionViewSource.GetDefaultView(AllRows);
    }

    /// <summary>Every document of the last run, before filtering.</summary>
    public BulkObservableCollection<TepDocumentRowViewModel> AllRows { get; } = new();

    /// <summary>The filtered view bound to the table; the header filters act on it.</summary>
    public ICollectionView Rows { get; }

    /// <summary>The warnings of the model snapshot the last run was calculated from.</summary>
    public BulkObservableCollection<string> Warnings { get; } = new();

    /// <summary>Whether the snapshot summary is available for the «i» hint.</summary>
    public bool HasSummary => !string.IsNullOrWhiteSpace(SummaryText);

    /// <summary>
    ///     The snapshot warnings for the «i» hint: the header and one line per warning — the gray
    ///     paragraph under the toolbar is not needed in the window.
    /// </summary>
    public string WarningsText => Warnings.Count == 0
        ? string.Empty
        : "Предупреждения сборки модели:" + Environment.NewLine + "• "
          + string.Join(Environment.NewLine + "• ", Warnings);

    /// <summary>Wires the table's header filters; idempotent.</summary>
    /// <param name="controller">The grid's filter controller.</param>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (controller is null) throw new ArgumentNullException(nameof(controller));
        if (_tableFilter is not null) return;

        _tableFilter = controller;
        _tableFilter.Changed += (_, _) => UpdateEmptyState();
    }

    /// <summary>Replaces the table with the documents and warnings of <paramref name="result" />.</summary>
    /// <param name="result">The result of the calculation runner.</param>
    public void ShowResult(TepCalculationResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));

        // Every corpus has its own ТЭП: the source counts must reflect the corpus the report was
        // calculated for, not the whole model.
        TepModelSnapshot snapshot = string.IsNullOrEmpty(result.Report.Corpus)
            ? result.Snapshot
            : result.Snapshot.FilterByCorpus(result.Report.Corpus!);
        var rows = snapshot.Documents
            .Select(document => new TepDocumentRowViewModel(
                document,
                snapshot.Elements.Count(element => string.Equals(element.DocumentKey, document.Key, StringComparison.Ordinal)),
                snapshot.Levels.Count(level => string.Equals(level.DocumentKey, document.Key, StringComparison.Ordinal))))
            .ToList();

        _hasRun = true;
        AllRows.ReplaceAll(rows);
        Warnings.ReplaceAll(result.Warnings);
        HasWarnings = result.Warnings.Count > 0;
        OnPropertyChanged(nameof(WarningsText));
        SummaryText = "Документов: " + snapshot.Documents.Count
            + " · элементов в снимке: " + snapshot.Elements.Count
            + " · уровней: " + snapshot.Levels.Count + ".";

        UpdateEmptyState();
    }

    /// <summary>Clears the table and the warnings; called when the active document changes.</summary>
    public void Reset()
    {
        _hasRun = false;
        AllRows.ReplaceAll(Array.Empty<TepDocumentRowViewModel>());
        Warnings.ReplaceAll(Array.Empty<string>());
        HasWarnings = false;
        OnPropertyChanged(nameof(WarningsText));
        SummaryText = string.Empty;
        _tableFilter?.ClearAllFilters();
        UpdateEmptyState();
    }

    partial void OnSummaryTextChanged(string value) => OnPropertyChanged(nameof(HasSummary));

    private void UpdateEmptyState()
    {
        IsEmpty = Rows.IsEmpty;
        EmptyMessage = !_hasRun ? NoRunMessage : AllRows.Count == 0 ? NoResultMessage : NoMatchesMessage;
    }
}
