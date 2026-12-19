using System.Windows.Controls;
using BimContour.Revit.RoomPurpose.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.RoomPurpose.Views;

/// <summary>
///     The «Назначение» tab: the conditions of the «Настройка» rules table and the single-condition
///     assignment run.
/// </summary>
public sealed partial class AssignTabView
{
    public AssignTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        ColumnWidthsPersistence.Track(ConditionsGrid, "RoomPurposeAssign", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnConditionsSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as AssignTabViewModel)?.SetSelectedCondition(ConditionsGrid.SelectedItem as AssignConditionRowViewModel);
}
