using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>
///     Держит чекбокс «выбрать все» в заголовке таблицы в согласии со строками: публикует
///     <c>true</c>, когда отмечены все строки, <c>false</c> — когда ни одной, и <see langword="null" />
///     (неопределённое состояние) — когда отмечена только часть. Строки переподписываются при каждой
///     пересборке таблицы, поэтому чекбокс всегда отражает то, что на экране.
/// </summary>
/// <remarks>
///     Копия общего паттерна из AssignerClass: модули в этом репозитории не ссылаются на чужие
///     сборки (Release-запечатывание вшивает в модуль только его собственные зависимости).
/// </remarks>
internal sealed class SelectAllTracker<TRow> where TRow : INotifyPropertyChanged
{
    private const string IsSelectedProperty = "IsSelected";

    private readonly Func<TRow, bool> _isSelected;
    private readonly Action<TRow, bool> _setSelected;
    private readonly Action<bool?> _publish;
    private readonly List<TRow> _rows = new();

    // Подавляет пересчёт на каждую строку, пока пачка выставляет состояние: иначе на большой
    // таблице происходил бы полный проход по всем строкам после каждой строки.
    private bool _isApplying;

    public SelectAllTracker(Func<TRow, bool> isSelected, Action<TRow, bool> setSelected, Action<bool?> publish)
    {
        _isSelected = isSelected ?? throw new ArgumentNullException(nameof(isSelected));
        _setSelected = setSelected ?? throw new ArgumentNullException(nameof(setSelected));
        _publish = publish ?? throw new ArgumentNullException(nameof(publish));
    }

    /// <summary>Заменяет отслеживаемые строки пересобранной таблицей и публикует состояние.</summary>
    public void Track(IEnumerable<TRow> rows)
    {
        foreach (var row in _rows) row.PropertyChanged -= OnRowChanged;
        _rows.Clear();

        foreach (var row in rows)
        {
            row.PropertyChanged += OnRowChanged;
            _rows.Add(row);
        }

        Recompute();
    }

    /// <summary>
    ///     Применяет чекбокс «выбрать все» ко всем строкам. <see langword="null" /> — вычисленное
    ///     неопределённое состояние, а не команда пользователя, поэтому ничего не меняет.
    /// </summary>
    public void Apply(bool? isAllSelected)
    {
        if (isAllSelected is null) return;
        ApplyTo(_rows, isAllSelected.Value);
    }

    /// <summary>Применяет значение к строкам одной пачкой и публикует состояние один раз.</summary>
    public void ApplyTo(IEnumerable<TRow> rows, bool isSelected)
    {
        _isApplying = true;
        try
        {
            foreach (var row in rows)
            {
                if (_isSelected(row) != isSelected) _setSelected(row, isSelected);
            }
        }
        finally
        {
            _isApplying = false;
        }

        Recompute();
    }

    private void Recompute()
    {
        if (_rows.Count == 0)
        {
            _publish(false);
            return;
        }

        var selected = _rows.Count(_isSelected);
        _publish(selected == 0 ? false : selected == _rows.Count ? true : (bool?)null);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_isApplying && e.PropertyName == IsSelectedProperty) Recompute();
    }
}
