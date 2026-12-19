using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using BimContour.Revit.CodeSchedules.ViewModels;
using BimContour.Revit.Ui.Tables;
using WpfBinding = System.Windows.Data.Binding;

namespace BimContour.Revit.CodeSchedules.Views;

/// <summary>
///     The «Матрица статей» tab. The category columns are data-driven: they are rebuilt whenever a
///     new match result produces a new category set, and every column carries the table filter path
///     so the shared filterable-table style works on the generated grid.
/// </summary>
public sealed partial class ArticleMatrixTabView
{
    private ArticleMatrixTabViewModel? _viewModel;

    public ArticleMatrixTabView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (_viewModel is not null) _viewModel.ColumnsChanged -= OnColumnsChanged;

        _viewModel = DataContext as ArticleMatrixTabViewModel;
        if (_viewModel is not null) _viewModel.ColumnsChanged += OnColumnsChanged;

        BuildColumns();
    }

    private void OnColumnsChanged(object? sender, EventArgs args) => BuildColumns();

    private void BuildColumns()
    {
        MatrixGrid.Columns.Clear();
        AddColumn("Код", "Code", 100);
        AddColumn("Статья", "Article", 1);
        AddColumn("Группа", "Group", 140);
        AddColumn("Метод", "MethodText", 130);
        AddColumn("Всего", "TotalText", 65);

        if (_viewModel is null) return;

        var categories = _viewModel.CategoryNames;
        for (var index = 0; index < categories.Count; index++)
        {
            var column = new DataGridTextColumn
            {
                Header = categories[index],
                Binding = new WpfBinding($"Cells[{index}].DisplayText"),
                Width = new DataGridLength(110),
                IsReadOnly = true,
                CanUserSort = true,
                SortMemberPath = $"Cells[{index}].DisplayText"
            };
            TableFiltering.SetFilterPath(column, $"Cells[{index}].DisplayText");
            MatrixGrid.Columns.Add(column);
        }
    }

    private void AddColumn(string header, string path, double width)
    {
        var column = new DataGridTextColumn
        {
            Header = header,
            Binding = new WpfBinding(path),
            Width = width <= 1
                ? new DataGridLength(1, DataGridLengthUnitType.Star)
                : new DataGridLength(width),
            IsReadOnly = true,
            CanUserSort = true,
            SortMemberPath = path
        };
        TableFiltering.SetFilterPath(column, path);
        MatrixGrid.Columns.Add(column);
    }

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (_viewModel?.CreateSpecificationCommand.CanExecute(null) != true) return;

        _viewModel.CreateSpecificationCommand.Execute(null);
        args.Handled = true;
    }
}
