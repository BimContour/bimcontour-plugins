using BimContour.Revit.MullionMerge.Core.Results;
using BimContour.Revit.Ui.Collections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.MullionMerge.ViewModels;

/// <summary>Results tab: one row per curtain wall of the processed type.</summary>
public sealed partial class ResultsTabViewModel : ObservableObject
{
    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = "Результатов пока нет. Выберите тип витража и нажмите «Применить».";

    public BulkObservableCollection<MergeResultRowViewModel> Rows { get; } = new();

    public string SourceDocumentKey { get; private set; } = string.Empty;

    public void ShowRun(MergeRunResult result, string summary, string documentKey)
    {
        Rows.ReplaceAll(result.Rows.Select(MergeResultRowViewModel.FromResult));
        SummaryText = summary;
        SourceDocumentKey = documentKey;
        IsEmpty = Rows.Count == 0;
        EmptyMessage = "В активном документе не найдено витражей выбранного типа.";
    }

    public void Reset()
    {
        Rows.Clear();
        SummaryText = string.Empty;
        SourceDocumentKey = string.Empty;
        IsEmpty = true;
        EmptyMessage = "Результатов пока нет. Выберите тип витража и нажмите «Применить».";
    }
}
