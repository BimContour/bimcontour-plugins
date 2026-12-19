using System.Diagnostics;
using System.IO;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     The export half of the «Справочники» tab: writes the edited rows as Revit's classification
///     file. That file is what fills the «Код по классификатору» dropdown and the read-only
///     «Описание по классификатору» of a project — the code set alone reaches Revit only as values
///     the plugin writes, without the descriptions.
/// </summary>
public sealed partial class CodesLibraryTabViewModel
{
    /// <summary>
    ///     Saves the current rows as a classification file under <c>Классификаторы/</c> and opens the
    ///     folder, so the path can be picked in Revit's «Настройки кода по классификатору».
    /// </summary>
    [RelayCommand]
    private void ExportToRevit()
    {
        if (EditRows.Count == 0)
        {
            SetStatus("Нет строк для экспорта: загрузите заготовку или добавьте строки.",
                StatusMessageType.Error);
            return;
        }

        if (!TryBuildEntries(out var entries)) return;
        if (!TryBuildTree(entries, out var tree)) return;

        // An unsaved set has no name yet; the file still needs a stable name the project can point
        // at, and «Классификатор» is what such a set is called in the window.
        var name = string.IsNullOrWhiteSpace(_loadedLibraryName) ? "Классификатор" : _loadedLibraryName!;

        string path;
        try
        {
            path = _classifiers.Save(name, tree);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось сохранить файл кода по классификатору «{Name}»", name);
            _notify.Error($"Не удалось сохранить файл кода по классификатору: {exception.Message}");
            SetStatus("Файл кода по классификатору не сохранён.", StatusMessageType.Error);
            return;
        }

        SetStatus(
            $"Файл «{Path.GetFileName(path)}» сохранён. В Ревите: «Управление» → «Дополнительные параметры» → «Код по классификатору» → «Обзор…».",
            StatusMessageType.Info);
        OpenFolder(Path.GetDirectoryName(path)!);
    }

    /// <summary>
    ///     Opens the classification folder in Explorer: the file is what the user points Revit's
    ///     project setting at, and regenerating it keeps the same path.
    /// </summary>
    private void OpenFolder(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Не удалось открыть папку «Классификаторы»");
            _notify.Error($"Не удалось открыть папку «Классификаторы»: {exception.Message}");
        }
    }
}
