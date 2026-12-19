using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace BimContour.Revit.DuplicateFinder.ViewModels;

/// <summary>
///     Keeps the results table's header master checkbox in sync with its rows: publishes
///     <c>true</c> when every row is checked, <c>false</c> when none is, and <see langword="null" />
///     (the indeterminate state) when only some are. Rows are re-subscribed whenever the table is
///     rebuilt, so the checkbox always reflects the rows on screen.
/// </summary>
internal sealed class SelectAllTracker<TRow> where TRow : INotifyPropertyChanged
{
    private const string IsSelectedProperty = "IsSelected";

    private readonly Func<TRow, bool> _isSelected;
    private readonly Action<TRow, bool> _setSelected;
    private readonly Action<bool?> _publish;
    private readonly List<TRow> _rows = new();

    // Suppresses the per-row recompute while a batch writes the row state; a large table would
    // otherwise rescan every row once per changed checkbox.
    private bool _isApplying;

    public SelectAllTracker(
        Func<TRow, bool> isSelected,
        Action<TRow, bool> setSelected,
        Action<bool?> publish)
    {
        _isSelected = isSelected ?? throw new ArgumentNullException(nameof(isSelected));
        _setSelected = setSelected ?? throw new ArgumentNullException(nameof(setSelected));
        _publish = publish ?? throw new ArgumentNullException(nameof(publish));
    }

    /// <summary>Replaces the tracked rows with a rebuilt table and republishes the state.</summary>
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
    ///     Applies the master checkbox to every row. <see langword="null" /> is the computed
    ///     indeterminate state rather than a user command, so it changes nothing.
    /// </summary>
    public void Apply(bool? isAllSelected)
    {
        if (isAllSelected is null) return;

        ApplyTo(_rows, isAllSelected.Value);
    }

    /// <summary>Applies the value to the given rows as one update and republishes the state once.</summary>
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
