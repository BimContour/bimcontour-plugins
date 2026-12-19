using System;
using System.IO;
using System.Linq;
using BimContour.Revit.ParameterValidator.Core.Classification;
using BimContour.Revit.ParameterValidator.Core.Validation;
using BimContour.Revit.ParameterValidator.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     The table half of the «Настройка» tab: choosing the workbook, reading it on the Revit thread
///     and showing the summary the analysis will work from.
/// </summary>
public sealed partial class SettingsTabViewModel
{
    partial void OnIsBusyChanged(bool value) => LoadTableCommand.NotifyCanExecuteChanged();

    /// <summary>Picks the .xlsx workbook; the file is read only on «Загрузить таблицу».</summary>
    [RelayCommand]
    private void BrowseTable()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите таблицу по заполнению BIM-модели",
            Filter = "Таблица Excel (*.xlsx)|*.xlsx|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;

        TableFilePath = dialog.FileName;
        ResetTableSummary();
        SetStatus("Таблица выбрана — нажмите «Загрузить таблицу», чтобы проверить её.", StatusMessageType.Info);
    }

    /// <summary>
    ///     Reads the table under the progress window and shows its summary: the sheet, the row, code
    ///     and placeholder-code counts, the parameters with allowed-value lists and the reading
    ///     warnings.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void LoadTable()
    {
        var path = TableFilePath.Trim();
        if (path.Length == 0)
        {
            SetStatus("Выберите файл таблицы.", StatusMessageType.Error);
            return;
        }

        if (!File.Exists(path))
        {
            SetStatus($"Файл не найден: {path}", StatusMessageType.Error);
            return;
        }

        if (!RunGuard.TryBegin())
        {
            SetStatus("Дождитесь завершения текущей операции.", StatusMessageType.Error);
            return;
        }

        IsBusy = true;
        _progress.Show("Чтение таблицы", _uiApplication?.MainWindowHandle ?? IntPtr.Zero);
        string? error = null;

        // Captured on the UI thread: the placeholder codes are part of the rules the summary
        // reports, and the field may change while the table is being read.
        var placeholderCodes = CodeListParser.Parse(PlaceholderCodes);

        _revit.Post(() =>
        {
            try
            {
                var table = _validationService.LoadTable(path);
                var rules = ValidationRuleSetBuilder.Build(table, placeholderCodes);
                _dispatcher.InvokeIfNeeded(() => ApplyTableSummary(table, rules));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ParameterValidator: не удалось прочитать таблицу.");
                error = $"Не удалось прочитать таблицу: {exception.Message}";
            }
            finally
            {
                // The modal notification can only be shown after the progress window is closed.
                _progress.Close();
            }

            if (error is not null)
            {
                _dispatcher.InvokeIfNeeded(() =>
                {
                    // A failed load must not leave the previous table's summary on screen.
                    ResetTableSummary();
                    SetStatus(error, StatusMessageType.Error);
                    Notifications.ShowError(error);
                });
            }

            RunGuard.End();
            _dispatcher.InvokeIfNeeded(() => IsBusy = false);
        });
    }

    private bool CanRun() => !IsBusy;

    private void ApplyTableSummary(ClassifierTable table, ValidationRuleSet rules)
    {
        HasTableSummary = true;
        TableSummary =
            $"Лист: «{table.SheetName}»\n" +
            $"Строк: {table.Rows.Count}\n" +
            $"Валидных кодов: {rules.ValidCodes.Count}\n" +
            $"Кодов-заглушек: {rules.PlaceholderCodes.Count}\n" +
            $"Параметров с перечнями: {rules.ValidValues.Count}";

        ParametersWithValues.Clear();
        foreach (var pair in rules.ValidValues.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            ParametersWithValues.Add($"{pair.Key} — {pair.Value.Count} значений");

        TableWarnings.Clear();
        foreach (var warning in table.Warnings) TableWarnings.Add(warning);
        HasWarnings = TableWarnings.Count > 0;

        SetStatus(
            $"Таблица загружена: строк {table.Rows.Count}, кодов {rules.ValidCodes.Count}.",
            StatusMessageType.Info);
    }
}
