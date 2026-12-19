using System.Linq;
using System.Windows.Controls;
using BimContour.Revit.ElementLength.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ElementLength.Views;

/// <summary>
///     The «Группы» tab: the section groups table with the mass input column and the actions over
///     the selected rows.
/// </summary>
public sealed partial class GroupsTabView
{
    public GroupsTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(GroupsGrid, "ElementLengthGroups", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as GroupsTabViewModel)?.SetSelectedRows(
            GroupsGrid.SelectedItems.Cast<SectionGroupRowViewModel>().ToList());
}
