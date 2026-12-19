using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using BimContour.Revit.ElementLength.Core.Definitions;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementLength.ViewModels;

/// <summary>
///     The «Записать» action: writes the entered masses into the type parameter on the Revit
///     thread.
/// </summary>
public sealed partial class GroupsTabViewModel
{
    /// <summary>
    ///     Writes the entered masses into the type parameter of the groups' elements — once per
    ///     element type — and stores the per-document settings, all in one transaction on the Revit
    ///     thread.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void WriteMass()
    {
        if (_uiApplication is null) return;

        var parameterName = _settings.TargetParameterName.Trim();
        if (parameterName.Length == 0)
        {
            SetStatus("Укажите имя параметра массы на вкладке «Настройки».", StatusMessageType.Error);
            return;
        }

        var rowsWithValue = Groups.Where(row => row.Group.MassPerMeterValue.HasValue).ToList();
        if (rowsWithValue.Count == 0)
        {
            SetStatus("Введите значение массы хотя бы для одной группы.", StatusMessageType.Error);
            return;
        }

        var assignments = CollectAssignmentsByKey();
        var settings = _settings.ToSettings(assignments.Values.ToList());
        var groups = rowsWithValue.Select(row => row.Group).ToList();

        var uiApplication = _uiApplication;
        IsBusy = true;
        _progress.Show("Назначение массы погонного метра", uiApplication.MainWindowHandle);
        _revit.Post(() =>
        {
            try
            {
                var document = uiApplication.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы записать массу.", StatusMessageType.Error));
                    return;
                }

                // Ids are document-local: writing groups of another document would hit same-numbered
                // elements that have nothing to do with the run.
                if (!IsSourceDocument(document))
                {
                    _dispatcher.InvokeIfNeeded(() => SetStatus(
                        "Группы относятся к другому документу — переключитесь на него или сгруппируйте заново.",
                        StatusMessageType.Error));
                    return;
                }

                var summary = _mass.Assign(document, parameterName, groups, settings, _progress.Report);
                _dispatcher.InvokeIfNeeded(() =>
                    SetStatus(summary.Format(), summary.HasProblems ? StatusMessageType.Error : StatusMessageType.Info));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to assign the mass per meter.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось записать массу: {exception.Message}", StatusMessageType.Error));
            }
            finally
            {
                _progress.Close();
                _dispatcher.InvokeIfNeeded(() => IsBusy = false);
            }
        });
    }

    /// <summary>The entered masses and densities keyed by the group key text, from the live rows.</summary>
    private Dictionary<string, GroupMassAssignment> CollectAssignmentsByKey()
    {
        var assignments = new Dictionary<string, GroupMassAssignment>();
        foreach (var row in Groups)
        {
            if (!row.Group.MassPerMeterValue.HasValue) continue;

            var key = row.Group.Key.ToString();
            assignments[key] = new GroupMassAssignment(key, row.Group.MassPerMeterValue.Value, row.Group.DensityKgPerCubicMeter);
        }

        return assignments;
    }
}
