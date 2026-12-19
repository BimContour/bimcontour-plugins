using System.Windows.Controls;

namespace BimContour.Revit.Tep.Views;

/// <summary>
///     The «Позиции» tab: the reference page of the ТЭП catalog — which positions are calculated and
///     by which method. The rows are built by the view model from the Core catalog and method
///     registry, so the tab is populated without a calculation.
/// </summary>
public sealed partial class TepCatalogView
{
    /// <summary>The prefix of the catalog table column-width keys in the plugin settings.</summary>
    public const string ColumnWidthsPrefix = "TepCatalog";

    /// <summary>Creates the tab view.</summary>
    public TepCatalogView()
    {
        InitializeComponent();
    }

    /// <summary>The catalog table; the window restores and persists its column widths.</summary>
    public DataGrid CatalogTable => CatalogGrid;
}
