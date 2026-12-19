using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Planning;
using BimContour.Revit.LevelParameter.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     Represents the data of the «Настройка» tab: the target parameter and the editable level
///     table. On every open the stored per-document settings are merged with the document's current
///     levels; the tab is the shared source of state the other tabs derive their work from.
/// </summary>
public sealed partial class SetupTabViewModel : StatusViewModelBase
{
    private readonly LevelParameterEngine _engine;
    private readonly ILogger<SetupTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    [ObservableProperty] private string _targetParameterName = string.Empty;

    public ObservableCollection<string> AvailableParameters { get; } = new();

    public ObservableCollection<LevelRowViewModel> Levels { get; } = new();

    public SetupTabViewModel(LevelParameterEngine engine, ILogger<SetupTabViewModel> logger)
    {
        _engine = engine;
        _logger = logger;
    }

    /// <summary>
    ///     Binds the tab to the active document. Runs synchronously inside the command's API context:
    ///     loads the stored settings, lists the document's levels and parameters and merges them into
    ///     the table, so the window opens already filled.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        if (uiApplication.ActiveUIDocument is null)
        {
            _dispatcher.InvokeIfNeeded(() =>
            {
                // Do not leave the previous document's table behind.
                AvailableParameters.Clear();
                Levels.Clear();
                TargetParameterName = string.Empty;
                SetStatus("Откройте документ, чтобы заполнить параметр этажа.", StatusMessageType.Error);
            });
            return;
        }

        try
        {
            var document = uiApplication.ActiveUIDocument.Document;
            var stored = new LevelSettingsStore(document).Load();
            var levels = _engine.ListLevels(document);
            var parameterNames = _engine.ListParameterNames(document);
            var plan = LevelPlanBuilder.Build(levels, stored);

            _dispatcher.InvokeIfNeeded(() =>
            {
                AvailableParameters.Clear();
                foreach (var name in parameterNames) AvailableParameters.Add(name);

                TargetParameterName = stored?.TargetParameterName ?? string.Empty;

                Levels.Clear();
                foreach (var row in plan)
                    Levels.Add(new LevelRowViewModel(row.Key, row.Name, row.IsIncluded, row.Value));

                SetStatus(string.Empty, StatusMessageType.Info);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to load level settings.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось загрузить настройки: {exception.Message}", StatusMessageType.Error));
        }
    }

    /// <summary>
    ///     The level table's live state as portable plan rows, for the tabs that derive their work
    ///     from it. Call on the UI thread.
    /// </summary>
    public IReadOnlyList<LevelPlanRow> ToPlanRows() =>
        Levels.Select(level => new LevelPlanRow(level.Key, level.Name, level.IsIncluded, level.Value)).ToList();

    /// <summary>
    ///     Selects or clears the participation flag on every level row.
    /// </summary>
    public void SelectAll(bool select)
    {
        foreach (var level in Levels)
            level.IsIncluded = select;
    }
}
