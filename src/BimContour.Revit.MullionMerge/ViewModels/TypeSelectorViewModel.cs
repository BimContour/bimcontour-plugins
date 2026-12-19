using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.MullionMerge.ViewModels;

/// <summary>Drop-down selector for one rule position: shows the selected type names and opens the project type list on demand.</summary>
public sealed partial class TypeSelectorViewModel : ObservableObject
{
    private readonly List<MergeTypeOption> _observedOptions = [];

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _summary = "Не выбрано";

    public TypeSelectorViewModel(ObservableCollection<MergeTypeOption> options)
    {
        Options = options;
        Options.CollectionChanged += (_, _) => SyncObservedOptions();
        SyncObservedOptions();
    }

    public ObservableCollection<MergeTypeOption> Options { get; }

    private void OnOptionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MergeTypeOption.IsSelected))
            UpdateSummary();
    }

    private void SyncObservedOptions()
    {
        foreach (var option in _observedOptions)
            option.PropertyChanged -= OnOptionPropertyChanged;
        _observedOptions.Clear();
        foreach (var option in Options)
        {
            option.PropertyChanged += OnOptionPropertyChanged;
            _observedOptions.Add(option);
        }
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var selectedNames = Options
            .Where(option => option.IsSelected)
            .Select(option => option.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        Summary = selectedNames.Count == 0 ? "Не выбрано" : string.Join("; ", selectedNames);
    }
}
