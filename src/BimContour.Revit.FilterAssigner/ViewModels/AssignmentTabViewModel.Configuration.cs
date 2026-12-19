using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Views;
using BimContour.Revit.Ui.Core.ElementFilter;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     The configuration half of the assignment tab: loading a stored configuration into the form
///     and keeping the category summaries and the type warning in sync.
/// </summary>
public sealed partial class AssignmentTabViewModel
{
    /// <summary>Included categories summary: none selected means every model category.</summary>
    public string IncludedCategoriesSummary => IncludedCategories.Any(category => category.IsSelected)
        ? $"Выбрано: {IncludedCategories.Count(category => category.IsSelected)}"
        : "Все модельные категории";

    /// <summary>Excluded categories summary.</summary>
    public string ExcludedCategoriesSummary => $"Исключено: {ExcludedCategories.Count(category => category.IsSelected)}";

    /// <summary>Whether at least one assignment rule writes to a type; drives the inline warning.</summary>
    public bool IsTypeWarningVisible => AssignmentRules.Any(rule => rule.TargetKind.Value == TargetKind.Type);

    /// <summary>
    ///     Fills the whole form from a stored configuration: presets, the document's saved
    ///     configuration and the restore-on-open action all reuse it.
    /// </summary>
    public void ApplyConfiguration(AssignmentConfiguration configuration, string? statusMessage = null)
    {
        PresetName = configuration.Name;
        SelectedScope = ScopeOption.All.FirstOrDefault(option => option.Value == configuration.Scope)
            ?? ScopeOption.All[0];
        SelectedLogic = LogicOption.All.FirstOrDefault(option => option.Value == configuration.Filter.Logic)
            ?? LogicOption.All[0];

        ApplyCategorySelection(IncludedCategories, configuration.Filter.CategoryKeys);
        ApplyCategorySelection(ExcludedCategories, configuration.ExcludedCategories);

        FilterRules.Clear();
        foreach (var rule in configuration.Filter.Rules)
        {
            FilterRules.Add(new FilterRuleRowViewModel(OperatorOption(rule.Operator), ToleranceText(rule.Tolerance))
            {
                ParameterName = rule.ParameterName,
                Value = rule.Value
            });
        }

        AssignmentRules.Clear();
        foreach (var rule in configuration.Rules)
        {
            AssignmentRules.Add(new AssignmentRuleRowViewModel(FindTargetKindOption(rule.TargetKind))
            {
                TargetParameterName = rule.TargetParameterName,
                ConstantValue = rule.ConstantValue
            });
        }

        UpdateCategorySummaries();
        RefreshTypeWarning();
        SetStatus(statusMessage ?? $"Конфигурация «{configuration.Name}» загружена.", StatusMessageType.Info);
    }

    [RelayCommand(CanExecute = nameof(CanEditCategories))]
    private void EditIncludedCategories() => PickCategories(IncludedCategories, "Категории для назначения");

    [RelayCommand(CanExecute = nameof(CanEditCategories))]
    private void EditExcludedCategories() => PickCategories(ExcludedCategories, "Исключённые категории");

    [RelayCommand]
    private void ResetIncludedCategories() => ResetCategories(IncludedCategories);

    [RelayCommand]
    private void ResetExcludedCategories() => ResetCategories(ExcludedCategories);

    private void PickCategories(ObservableCollection<CategoryCheckItem> categories, string title)
    {
        if (!IsCatalogReady)
        {
            // The commands are disabled until the catalog is loaded; this guard covers a keyboard
            // invocation and explains the wait instead of showing the old dead-end error.
            SetStatus("Категории ещё загружаются — список откроется после загрузки.", StatusMessageType.Info);
            return;
        }

        var selected = categories.Where(category => category.IsSelected)
            .Select(category => category.BuiltInName)
            .ToList();
        var picked = CategoriesDialog.Pick(FindOwnerWindow(), title, categories, selected);
        var pickedSet = new HashSet<string>(picked, StringComparer.Ordinal);

        foreach (var category in categories)
            category.IsSelected = pickedSet.Contains(category.BuiltInName);

        UpdateCategorySummaries();
    }

    private void ResetCategories(ObservableCollection<CategoryCheckItem> categories)
    {
        foreach (var category in categories) category.IsSelected = false;
        UpdateCategorySummaries();
    }

    private void UpdateCategorySummaries()
    {
        OnPropertyChanged(nameof(IncludedCategoriesSummary));
        OnPropertyChanged(nameof(ExcludedCategoriesSummary));
    }

    private void RefreshTypeWarning() => OnPropertyChanged(nameof(IsTypeWarningVisible));

    private static FilterOperatorOption DefaultOperator()
        => FilterOperatorOption.All.First(option => option.Value == ParameterRuleOperator.Contains);

    private static FilterOperatorOption OperatorOption(ParameterRuleOperator value)
        => FilterOperatorOption.All.FirstOrDefault(option => option.Value == value) ?? DefaultOperator();

    private static TargetKindOption FindTargetKindOption(TargetKind value)
        => TargetKindOption.All.FirstOrDefault(option => option.Value == value) ?? TargetKindOption.All[0];

    private static string ToleranceText(double tolerance)
        => tolerance.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static void ApplyCategorySelection(
        ObservableCollection<CategoryCheckItem> categories,
        IReadOnlyList<string> selectedNames)
    {
        var selected = new HashSet<string>(selectedNames, StringComparer.Ordinal);
        foreach (var category in categories)
            category.IsSelected = selected.Contains(category.BuiltInName);
    }
}
