using System.Linq;
using System.Windows.Controls;
using BimContour.Revit.Cutoff.ViewModels;

namespace BimContour.Revit.Cutoff.Views;

/// <summary>The results tab: the shared table of the last operations.</summary>
public sealed partial class ResultsTabView : UserControl
{
    /// <summary>Creates the view.</summary>
    public ResultsTabView()
    {
        InitializeComponent();
    }

    /// <summary>
    ///     Передаёт в модель представления выделенные строки: «Выделить в модели» и «Копировать Id»
    ///     должны работать с ними, а не со всей таблицей результатов.
    /// </summary>
    private void OnResultsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not ResultsTabViewModel viewModel) return;

        var selected = ResultsGrid.SelectedItems.OfType<ResultRowViewModel>();
        viewModel.SetSelectedRows(selected.ToList());
    }
}
