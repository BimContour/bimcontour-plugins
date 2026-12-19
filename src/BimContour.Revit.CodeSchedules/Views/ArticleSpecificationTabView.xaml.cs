using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using BimContour.Revit.CodeSchedules.ViewModels;
using BimContour.Revit.Ui.Tables;
using WpfBinding = System.Windows.Data.Binding;

namespace BimContour.Revit.CodeSchedules.Views;

/// <summary>
///     The live specification tab. The parameter columns are data-driven: they follow the article's
///     ordered required parameters and are rebuilt when the article changes in the semantic model.
/// </summary>
public sealed partial class ArticleSpecificationTabView
{
    private static readonly Brush MissingValueBrush = Frozen(180, 50, 50);

    private ArticleSpecificationTabViewModel? _viewModel;

    public ArticleSpecificationTabView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (_viewModel is not null) _viewModel.ColumnsChanged -= OnColumnsChanged;

        _viewModel = DataContext as ArticleSpecificationTabViewModel;
        if (_viewModel is not null) _viewModel.ColumnsChanged += OnColumnsChanged;

        BuildColumns();
    }

    private void OnColumnsChanged(object? sender, EventArgs args) => BuildColumns();

    private void BuildColumns()
    {
        SpecificationGrid.Columns.Clear();
        AddTextColumn("ID", "ElementId", 70);
        AddTextColumn("Категория", "Category", 130);
        AddStarColumn("Семейство и типоразмер", "FamilyAndType");
        AddStarColumn("Имя", "Name");

        if (_viewModel is null) return;

        for (var index = 0; index < _viewModel.Columns.Count; index++)
        {
            var column = new DataGridTextColumn
            {
                Header = _viewModel.Columns[index],
                Binding = new WpfBinding($"Cells[{index}].DisplayText"),
                Width = new DataGridLength(110),
                IsReadOnly = true,
                CanUserSort = true,
                SortMemberPath = $"Cells[{index}].DisplayText",
                ElementStyle = CellStyle(index)
            };
            TableFiltering.SetFilterPath(column, $"Cells[{index}].DisplayText");
            SpecificationGrid.Columns.Add(column);
        }

        var status = new DataGridTemplateColumn
        {
            Header = "Статус",
            CellTemplate = (DataTemplate)FindResource("StatusCellTemplate"),
            Width = new DataGridLength(150),
            IsReadOnly = true,
            CanUserSort = true,
            SortMemberPath = "StatusText"
        };
        TableFiltering.SetFilterPath(status, "StatusText");
        TableFiltering.SetValuesOnly(status, true);
        SpecificationGrid.Columns.Add(status);
    }

    private void AddTextColumn(string header, string path, double width)
    {
        var column = new DataGridTextColumn
        {
            Header = header,
            Binding = new WpfBinding(path),
            Width = new DataGridLength(width),
            IsReadOnly = true,
            CanUserSort = true,
            SortMemberPath = path
        };
        TableFiltering.SetFilterPath(column, path);
        SpecificationGrid.Columns.Add(column);
    }

    private void AddStarColumn(string header, string path)
    {
        var column = new DataGridTextColumn
        {
            Header = header,
            Binding = new WpfBinding(path),
            Width = new DataGridLength(1, DataGridLengthUnitType.Star),
            IsReadOnly = true,
            CanUserSort = true,
            SortMemberPath = path
        };
        TableFiltering.SetFilterPath(column, path);
        SpecificationGrid.Columns.Add(column);
    }

    private static Style CellStyle(int index)
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(ToolTipService.ToolTipProperty, new WpfBinding($"Cells[{index}].ToolTip")));

        var missing = new DataTrigger
        {
            Binding = new WpfBinding($"Cells[{index}].IsFilled"),
            Value = false
        };
        missing.Setters.Add(new Setter(TextBlock.ForegroundProperty, MissingValueBrush));
        style.Triggers.Add(missing);
        return style;
    }

    private static Brush Frozen(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
