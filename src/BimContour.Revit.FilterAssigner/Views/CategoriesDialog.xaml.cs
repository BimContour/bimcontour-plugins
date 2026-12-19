using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.FilterAssigner.ViewModels;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.FilterAssigner.Views;

/// <summary>
///     A modal picker of the model categories offered by the filter. The list is filtered by name;
///     on cancel the caller keeps its previous selection.
/// </summary>
public sealed partial class CategoriesDialog : Window
{
    private readonly List<CategoryCheckItem> _options;
    private readonly ICollectionView _view;

    private CategoriesDialog(IEnumerable<CategoryCheckItem> options, string title)
    {
        InitializeComponent();
        Theme.Apply(this);
        Title = title;

        _options = options.ToList();
        _view = CollectionViewSource.GetDefaultView(_options);
        _view.Filter = MatchesSearch;
        CategoryList.ItemsSource = _view;
    }

    /// <summary>The checked <c>BuiltInCategory</c> names; valid after the dialog is accepted.</summary>
    public IReadOnlyList<string> Picked { get; private set; } = Array.Empty<string>();

    /// <summary>
    ///     Shows the modal picker with <paramref name="selected" /> pre-checked and returns the
    ///     checked <c>BuiltInCategory</c> names. A dismissed dialog keeps the previous selection.
    /// </summary>
    public static IReadOnlyList<string> Pick(
        Window? owner,
        string title,
        IReadOnlyList<CategoryCheckItem> all,
        IReadOnlyList<string> selected)
    {
        if (all is null) throw new ArgumentNullException(nameof(all));

        selected ??= Array.Empty<string>();
        var checkedNames = new HashSet<string>(selected, StringComparer.Ordinal);

        var options = all
            .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(item => new CategoryCheckItem(new CategoryOption(item.BuiltInName, item.DisplayName))
            {
                IsSelected = checkedNames.Contains(item.BuiltInName)
            });

        var dialog = new CategoriesDialog(options, title);
        if (owner is not null)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        return dialog.ShowDialog() == true ? dialog.Picked : selected;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Picked = _options
            .Where(option => option.IsSelected)
            .Select(option => option.BuiltInName)
            .ToList();

        DialogResult = true;
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e) => _view.Refresh();

    private bool MatchesSearch(object item)
    {
        var search = (SearchBox.Text ?? string.Empty).Trim();
        if (search.Length == 0) return true;

        return item is CategoryCheckItem option
               && (option.DisplayName.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0
                   || option.BuiltInName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
    }
}
