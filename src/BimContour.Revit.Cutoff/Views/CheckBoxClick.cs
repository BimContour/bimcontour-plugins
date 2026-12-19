using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BimContour.Revit.Cutoff.Views;

/// <summary>
///     Одиночный клик по чекбоксу в ячейке таблицы: DataGrid тратит первый клик на выбор
///     строки/вход в редактирование, поэтому сам чекбокс срабатывает только со второго клика.
///     Обработчик предпросмотра клика на сетке переключает чекбокс сразу и гасит событие, не давая
///     DataGrid перехватить его.
/// </summary>
internal static class CheckBoxClick
{
    /// <summary>
    ///     Переключает чекбокс, по которому пришёлся клик. Возвращает <see langword="false" />,
    ///     если клик был не по чекбоксу (тогда событие обрабатывает сама сетка).
    /// </summary>
    public static bool ToggleFromEvent(MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return false;
        if (e.OriginalSource is not DependencyObject source) return false;

        var checkBox = FindAncestor<CheckBox>(source);
        if (checkBox is null || !checkBox.IsEnabled) return false;

        // Мастер-чекбокс трёхпозиционный: из «отмечены все» — снять, из «ничего»/«частично» —
        // отметить все. Для строки это обычное переключение.
        checkBox.IsChecked = checkBox.IsChecked != true;
        e.Handled = true;
        return true;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = current is Visual ? VisualTreeHelper.GetParent(current) : null;
        }

        return null;
    }
}
