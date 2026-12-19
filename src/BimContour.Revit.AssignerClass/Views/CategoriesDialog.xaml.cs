using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BimContour.Revit.AssignerClass.ViewModels;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.AssignerClass.Views;

/// <summary>
///     A modal picker of document categories — the categories excluded from the AI classification.
///     The category list is filtered by name; on cancel the caller keeps its previous selection.
/// </summary>
public sealed partial class CategoriesDialog : Window
{
    private const string DefaultTitle = "Категории";

    private const string DefaultPrompt = "Отметьте категории.";

    private readonly List<CategoryOptionViewModel> _options;
    private readonly ICollectionView _view;

    private CategoriesDialog(
        IEnumerable<CategoryOptionViewModel> options,
        string? title,
        string? prompt)
    {
        InitializeComponent();
        Theme.Apply(this);

        Title = string.IsNullOrWhiteSpace(title) ? DefaultTitle : title;
        PromptText.Text = string.IsNullOrWhiteSpace(prompt) ? DefaultPrompt : prompt;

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
    ///     <paramref name="title" /> and <paramref name="prompt" /> override the default wording.
    /// </summary>
    public static IReadOnlyList<string> Pick(
        Window? owner,
        IReadOnlyList<CategoryOptionViewModel> all,
        IReadOnlyList<string> selected,
        string? title = null,
        string? prompt = null)
    {
        if (all is null) throw new ArgumentNullException(nameof(all));

        selected ??= Array.Empty<string>();
        var checkedNames = new HashSet<string>(selected, StringComparer.Ordinal);

        var options = all
            .OrderBy(option => option.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(option => new CategoryOptionViewModel(
                option.BicName,
                option.DisplayName,
                checkedNames.Contains(option.BicName)));

        var dialog = new CategoriesDialog(options, title, prompt);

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
            .Select(option => option.BicName)
            .ToList();

        DialogResult = true;
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e) => _view.Refresh();

    private bool MatchesSearch(object item)
    {
        var search = (SearchBox.Text ?? string.Empty).Trim();
        if (search.Length == 0) return true;

        return item is CategoryOptionViewModel option
               && (option.DisplayName.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0
                   || option.BicName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
    }
}
