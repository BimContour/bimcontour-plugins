using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Core.Filtering;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Core.ElementFilter;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.FilterAssigner.ViewModels;

public sealed partial class AssignmentTabViewModel
{
    /// <summary>
    ///     Validates the form and builds the configuration, or reports the first problem in the
    ///     status bar and returns <see langword="null" />. Blank rule rows are skipped; a row with a
    ///     parameter but no value is an error, not a silent drop.
    /// </summary>
    private AssignmentConfiguration? BuildConfiguration()
    {
        try
        {
            var name = string.IsNullOrWhiteSpace(PresetName) ? "Операция" : PresetName.Trim();
            var assignmentRules = BuildAssignmentRules();
            if (assignmentRules is null) return null;

            var filterRules = BuildFilterRules();
            if (filterRules is null) return null;

            var categories = IncludedCategories
                .Where(category => category.IsSelected)
                .Select(category => category.BuiltInName)
                .ToList();
            var excluded = ExcludedCategories
                .Where(category => category.IsSelected)
                .Select(category => category.BuiltInName)
                .ToList();

            var filter = new ElementFilterDefinition(categories, filterRules, SelectedLogic.Value);
            return new AssignmentConfiguration(name, SelectedScope.Value, filter, excluded, assignmentRules);
        }
        catch (ArgumentException exception)
        {
            SetStatus(exception.Message, StatusMessageType.Error);
            return null;
        }
    }

    private List<AssignmentRule>? BuildAssignmentRules()
    {
        var rules = new List<AssignmentRule>();
        foreach (var row in AssignmentRules)
        {
            var parameterName = NullIfEmpty(row.TargetParameterName);
            var value = NullIfEmpty(row.ConstantValue);
            if (parameterName is null && value is null) continue; // an unused blank row

            if (parameterName is null)
            {
                SetStatus("Укажите параметр назначения.", StatusMessageType.Error);
                return null;
            }

            if (value is null)
            {
                SetStatus($"Укажите значение для параметра «{parameterName}».", StatusMessageType.Error);
                return null;
            }

            rules.Add(new AssignmentRule(parameterName, value, row.TargetKind.Value));
        }

        if (rules.Count == 0)
        {
            SetStatus("Добавьте хотя бы одно назначение.", StatusMessageType.Error);
            return null;
        }

        return rules;
    }

    private List<ParameterEqualityRule>? BuildFilterRules()
    {
        var rules = new List<ParameterEqualityRule>();
        foreach (var row in FilterRules)
        {
            var parameterName = NullIfEmpty(row.ParameterName);
            // «Параметр существует» compares no value; a leftover text in the cell is not persisted.
            var value = row.Operator.Value == ParameterRuleOperator.Exists ? string.Empty : row.Value ?? string.Empty;
            if (parameterName is null && string.IsNullOrWhiteSpace(value)) continue; // an unused blank row

            if (parameterName is null)
            {
                SetStatus("Укажите параметр в правиле фильтра.", StatusMessageType.Error);
                return null;
            }

            if (!TryParseTolerance(row.Tolerance, out var tolerance)) return null;

            // Persisted configurations store canonical English pseudo names, not localized aliases.
            parameterName = FilterPlan.NormalizeParameterName(parameterName);
            rules.Add(new ParameterEqualityRule(parameterName, value, row.Operator.Value, tolerance));
        }

        return rules;
    }

    private bool TryParseTolerance(string text, out double tolerance)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            tolerance = _defaultTolerance;
            return true;
        }

        if (NumericTextParser.TryParseNumber(text, out tolerance, out _) && tolerance > 0) return true;

        SetStatus($"Некорректный допуск «{text}»: нужно положительное число.", StatusMessageType.Error);
        return false;
    }

    /// <summary>
    ///     Перезагружает каталоги активного документа. Категории перечисляются синхронно, прямо в
    ///     контексте Revit API (команда открытия окна и событие <c>DocumentOpened</c>): перечисление
    ///     категорий быстрое, поэтому списки категорий заполнены уже при показе окна. Медленный обход
    ///     всех экземпляров ради имён параметров выполняется отдельным действием на Revit-потоке и
    ///     кнопку «Назначить» не блокирует.
    /// </summary>
    public void RefreshCatalogs()
    {
        RefreshCategoryCatalog();
        RefreshParameterNames();
    }

    /// <summary>
    ///     Загружает каталог категорий активного документа и раскладывает его по спискам выбора.
    ///     Каталог перечитывается и действием на Revit-потоке (см. <see cref="RefreshParameterNames" />):
    ///     в обработчике <c>DocumentOpened</c> активным может быть ещё предыдущий документ, а ошибка
    ///     не должна уходить в диспетчер Revit.
    /// </summary>
    private void RefreshCategoryCatalog()
    {
        if (_uiApplication?.ActiveUIDocument?.Document is not { } document) return;

        try
        {
            var options = _catalog.ListCategories(document);
            _dispatcher.InvokeIfNeeded(() => ApplyCategoryOptions(options));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "FilterAssigner: не удалось загрузить каталог категорий.");
        }
    }

    private void ApplyCategoryOptions(IReadOnlyList<CategoryOption> options)
    {
        // Existing checkboxes keep their state: reopening the window or opening another document
        // must not reset the category choices.
        SyncCategories(IncludedCategories, options, _ => false);
        var excludedByDefault = new HashSet<string>(
            AssignmentConfiguration.DefaultExcludedCategories,
            StringComparer.Ordinal);
        SyncCategories(ExcludedCategories, options, excludedByDefault.Contains);

        UpdateCategorySummaries();
        IsCatalogReady = true;
    }

    private void RefreshParameterNames()
    {
        if (_uiApplication is null) return;
        var uiApplication = _uiApplication;

        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null) return;

                // The synchronous load above fills the lists before the window is shown when the
                // command opens it; the DocumentOpened handler instead can still see the previous
                // ActiveUIDocument: Revit does not guarantee that the new document is active inside
                // the event. This action runs after the event, so it reloads the cheap category
                // catalog for the document that is active now; the sync is idempotent and keeps the
                // checkbox selection.
                var options = _catalog.ListCategories(document);
                _dispatcher.InvokeIfNeeded(() => ApplyCategoryOptions(options));

                var names = _catalog.ListAssignableParameterNames(document, TargetKind.Instance)
                    .Concat(_catalog.ListAssignableParameterNames(document, TargetKind.Type))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var filterNames = names
                    .Concat(PseudoParameter.Catalog.Select(parameter =>
                        parameter.Aliases.Count > 0 ? parameter.Aliases[0] : parameter.CanonicalName))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                _dispatcher.InvokeIfNeeded(() =>
                {
                    ReplaceNames(AvailableFilterParameters, filterNames);
                    ReplaceNames(AvailableTargetParameters, names);
                });
            }
            catch (Exception exception)
            {
                // The lambda runs outside the try around BeginInvoke: guard it on its own.
                // The category catalog may already be loaded (a retried pass could abort before it):
                // the message stays generic so it does not blame a catalog that is in place.
                _logger.LogError(exception, "FilterAssigner: не удалось загрузить каталоги модели.");
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    "Не удалось загрузить каталоги модели.",
                    StatusMessageType.Error));
            }
        });
    }

    private static void ReplaceNames(ObservableCollection<string> target, IReadOnlyList<string> names)
    {
        target.Clear();
        foreach (var name in names) target.Add(name);
    }

    private static void SyncCategories(
        ObservableCollection<CategoryCheckItem> items,
        IReadOnlyList<CategoryOption> options,
        Func<string, bool> defaultSelection)
    {
        var existing = new HashSet<string>(items.Select(item => item.BuiltInName), StringComparer.Ordinal);
        var offered = new HashSet<string>(options.Select(option => option.BuiltInName), StringComparer.Ordinal);

        for (var index = items.Count - 1; index >= 0; index--)
        {
            if (!offered.Contains(items[index].BuiltInName)) items.RemoveAt(index);
        }

        foreach (var option in options)
        {
            if (existing.Contains(option.BuiltInName)) continue;
            items.Add(new CategoryCheckItem(option) { IsSelected = defaultSelection(option.BuiltInName) });
        }
    }

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    ///     Finds the window to own a modal dialog: the plugin window the focused control belongs to,
    ///     or the active WPF window as a fallback.
    /// </summary>
    private static Window? FindOwnerWindow()
    {
        if (Keyboard.FocusedElement is DependencyObject focused)
        {
            var window = Window.GetWindow(focused);
            if (window is not null) return window;
        }

        return Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive);
    }
}
