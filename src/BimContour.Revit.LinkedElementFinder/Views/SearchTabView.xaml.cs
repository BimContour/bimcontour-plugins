using System.Windows;
using System.Windows.Controls;
using BimContour.Revit.LinkedElementFinder.ViewModels;

namespace BimContour.Revit.LinkedElementFinder.Views;

/// <summary>
///     The «Поиск» tab: the searchable models, the element id list and the commands that run the
///     search or pick an element in a link.
/// </summary>
public sealed partial class SearchTabView
{
    /// <summary>Initializes the tab.</summary>
    public SearchTabView()
    {
        InitializeComponent();
    }

    internal DataGrid SourcesGrid => SourcesTable;

    private void OnSelectAllSourcesChecked(object sender, RoutedEventArgs args)
        => (DataContext as SearchTabViewModel)?.SetAllSourcesSelected(true);

    private void OnSelectAllSourcesUnchecked(object sender, RoutedEventArgs args)
        => (DataContext as SearchTabViewModel)?.SetAllSourcesSelected(false);
}
