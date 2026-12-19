using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BimContour.Revit.ModelComparer.ViewModels;
using BimContour.Revit.Ui.Tables;
using Binding = System.Windows.Data.Binding;

namespace BimContour.Revit.ModelComparer.Views;

/// <summary>
///     The «Параметры» tab: the required parameters of the selected code are dynamic table columns,
///     because the column set comes from the classifier table and changes with the code. The columns are
///     built in code behind from <see cref="ParametersTabViewModel.ParameterNames" />; the static
///     columns (status, category, name, family, type, level) are declared in XAML. Every column,
///     static or dynamic, is filtered by the value it displays; the room purpose column offers its
///     distinct values as a list, because the purposes are a naturally small enumerable set.
/// </summary>
public sealed partial class ParametersTabView
{
    /// <summary>The number of the XAML-declared columns the dynamic ones are appended to.</summary>
    private const int StaticColumnCount = 6;

    private ParametersTabViewModel? _viewModel;

    /// <summary>Initializes the tab and wires the dynamic columns to the view model.</summary>
    public ParametersTabView()
    {
        InitializeComponent();

        // A DataGrid coerces FrozenColumnCount to the number of columns that exist when the value
        // is assigned, and the XAML attributes are applied before the declared columns. The freeze
        // is therefore restored after the static columns are in place.
        ParametersTable.FrozenColumnCount = StaticColumnCount;

        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (_viewModel is not null) _viewModel.ParameterColumnsChanged -= OnParameterColumnsChanged;

        _viewModel = args.NewValue as ParametersTabViewModel;
        if (_viewModel is not null)
        {
            _viewModel.ParameterColumnsChanged += OnParameterColumnsChanged;
            _viewModel.AttachTableFilter(TableFiltering.EnsureController(ParametersTable));
        }

        RebuildParameterColumns();
    }

    private void OnParameterColumnsChanged() => RebuildParameterColumns();

    private void RebuildParameterColumns()
    {
        DropDynamicColumnSort();

        while (ParametersTable.Columns.Count > StaticColumnCount)
            ParametersTable.Columns.RemoveAt(ParametersTable.Columns.Count - 1);

        var parameterNames = _viewModel?.ParameterNames ?? Array.Empty<string>();
        for (var index = 0; index < parameterNames.Count; index++)
            ParametersTable.Columns.Add(CreateParameterColumn(parameterNames[index], index));
    }

    /// <summary>
    ///     Drops the sort descriptions that point at a dynamic parameter column. The column index
    ///     shifts with the parameter set of the selected code, so a sort left from the previous set
    ///     would order the new one by the wrong value; sorts on the static columns stay valid and
    ///     are kept. The removed columns take their header glyphs with them, so no stale arrow is
    ///     left behind.
    /// </summary>
    private void DropDynamicColumnSort()
    {
        if (ParametersTable.ItemsSource is null) return;

        var view = CollectionViewSource.GetDefaultView(ParametersTable.ItemsSource);
        if (view is null) return;

        for (var index = view.SortDescriptions.Count - 1; index >= 0; index--)
        {
            if (view.SortDescriptions[index].PropertyName.StartsWith("Cells[", StringComparison.Ordinal))
                view.SortDescriptions.RemoveAt(index);
        }
    }

    private static DataGridTextColumn CreateParameterColumn(string parameterName, int index)
    {
        var column = new DataGridTextColumn
        {
            Header = parameterName,
            Width = DataGridLength.Auto,
            Binding = new Binding($"Cells[{index}].DisplayText"),

            // Explicit sort path: a DataGridTemplateColumn-like header click needs one, and it is
            // the same path the cells display, so the column sorts by what the user sees.
            SortMemberPath = $"Cells[{index}].DisplayText",
            ElementStyle = CreateCellStyle(index)
        };

        // The filter of a code-built column reads the same cell: its path addresses the parameter
        // cell of the row.
        TableFiltering.SetFilterPath(column, $"Cells[{index}].DisplayText");

        if (IsValueListParameter(parameterName))
            TableFiltering.SetValuesOnly(column, true);

        return column;
    }

    /// <summary>
    ///     Whether the parameter's column filter lists the column's distinct values instead of asking
    ///     for a text search. Room purposes are a naturally small enumerable set (МОП, «Собственник
    ///     (офис)», …): the list shows which purposes the rows hold, while a text search cannot. The
    ///     other required parameters are free-form texts and codes, where the text search is better.
    /// </summary>
    private static bool IsValueListParameter(string parameterName) =>
        string.Equals(
            parameterName,
            ModelComparerConstants.RoomPurposeParameterName,
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     The cell style: the row's value text, the full old/new pair in the tooltip and the accent
    ///     foreground of a changed value.
    /// </summary>
    private static Style CreateCellStyle(int index)
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
        style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding($"Cells[{index}].ToolTip")));

        var changed = new DataTrigger
        {
            Binding = new Binding($"Cells[{index}].IsChanged"),
            Value = true
        };
        changed.Setters.Add(new Setter(
            TextBlock.ForegroundProperty,
            new DynamicResourceExtension("AccentFillColorDefaultBrush")));
        style.Triggers.Add(changed);

        return style;
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs args)
        => _viewModel?.SetSelectedRows(ParametersTable.SelectedItems.Cast<ParameterRowViewModel>().ToList());
}
