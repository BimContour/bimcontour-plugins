using System.Windows.Controls;
using BimContour.Revit.RoomPurpose.ViewModels;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.RoomPurpose.Views;

/// <summary>
///     The «Настройка» tab: the target parameter, the door filter and the editable rules table.
/// </summary>
public sealed partial class SetupTabView
{
    public SetupTabView()
    {
        InitializeComponent();

        var store = Host.GetService<JsonSettingsStore<AppSettings>>();
        // The widths are keyed by column index, and the rules table changed its layout: the narrow «№»
        // column, the room pair source and the renamed «Содержит» marker column. The new key keeps the
        // old saved widths from being applied to the new columns (they could push the table back into
        // a horizontal scrollbar).
        ColumnWidthsPersistence.Track(RulesGrid, "RoomPurposeRulesV2", () => store.Load(), s => store.Save((AppSettings)s));
    }

    private void OnRulesSelectionChanged(object sender, SelectionChangedEventArgs e)
        => (DataContext as SetupTabViewModel)?.SetSelectedRule(RulesGrid.SelectedItem as RuleRowViewModel);
}
