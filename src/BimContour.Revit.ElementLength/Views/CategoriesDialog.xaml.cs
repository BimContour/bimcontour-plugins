using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BimContour.Revit.ElementLength.ViewModels;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.ElementLength.Views;

/// <summary>
///     A modal picker of the included categories of the «Настройки» tab. The list is filtered by
///     name; on cancel the caller keeps its previous selection, and «ОК» is disabled while nothing
///     is checked — an empty selection cannot produce a grouping run.
/// </summary>
public sealed partial class CategoriesDialog : Window
{
    private readonly List<IncludedCategoryOptionViewModel> _options;
    private readonly ICollectionView _view;

    private CategoriesDialog(IEnumerable<IncludedCategoryOptionViewModel> options, string title)
    {
        InitializeComponent();
        Theme.Apply(this);
        Title = title;

        _options = options.ToList();
        foreach (var option in _options) option.PropertyChanged += OnOptionPropertyChanged;
        _view = CollectionViewSource.GetDefaultView(_options);
        _view.Filter = MatchesSearch;
        CategoryList.ItemsSource = _view;
        UpdateOkButton();
    }

    /// <summary>The checked category element ids; valid after the dialog is accepted.</summary>
    public IReadOnlyList<long> Picked { get; private set; } = Array.Empty<long>();

    /// <summary>
    ///     Shows the modal picker with <paramref name="selected" /> pre-checked and returns the
    ///     checked category element ids. A dismissed dialog keeps the previous selection.
    /// </summary>
    public static IReadOnlyList<long> Pick(
        Window? owner,
        string title,
        IReadOnlyList<IncludedCategoryOptionViewModel> all,
        IReadOnlyList<long> selected)
    {
        if (all is null) throw new ArgumentNullException(nameof(all));

        selected ??= Array.Empty<long>();
        var checkedIds = new HashSet<long>(selected);

        var options = all
            .OrderBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(option => new IncludedCategoryOptionViewModel(
                option.Id,
                option.Name,
                checkedIds.Contains(option.Id)));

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
            .Where(option => option.IsIncluded)
            .Select(option => option.Id)
            .ToList();

        DialogResult = true;
    }

    private void OnOptionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IncludedCategoryOptionViewModel.IsIncluded)) UpdateOkButton();
    }

    private void UpdateOkButton() => OkButton.IsEnabled = _options.Any(option => option.IsIncluded);

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e) => _view.Refresh();

    private bool MatchesSearch(object item)
    {
        var search = (SearchBox.Text ?? string.Empty).Trim();
        if (search.Length == 0) return true;

        return item is IncludedCategoryOptionViewModel option
               && option.Name.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
    }
}
