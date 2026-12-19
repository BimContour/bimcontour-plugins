using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     Represents the «Планы» tab: one floor plan per included level, created on the level itself
///     with the chosen plan template and the level's isolation filter.
/// </summary>
public sealed class PlansTabViewModel : LevelViewsTabViewModel
{
    public PlansTabViewModel(
        RevitTaskExecutor revit,
        LevelViewService service,
        SetupTabViewModel setupTab,
        ProgressWindowService progress,
        ILogger<LevelViewsTabViewModel> logger)
        : base(revit, service, setupTab, progress, logger)
    {
        EmptyMessage = EmptyPlanMessage;
    }

    protected override LevelViewKind Kind => LevelViewKind.FloorPlan;

    /// <summary>The «Планы» tab is the only one that lets the user drop the level isolation filter.</summary>
    public override bool ShowApplyFilterToggle => true;

    public override string StepTitle => "Шаг 5. Планы этажей";

    protected override string EmptyPlanMessage =>
        "Отметьте уровни на вкладке «Настройка», чтобы увидеть планы этажей.";

    protected override string NoDocumentMessage => "Откройте документ, чтобы увидеть планы этажей.";

    protected override string NoTemplatesMessage =>
        "В документе нет шаблонов планов — создайте шаблон вида плана.";

    protected override string CreateProgressTitle => "Создание планов этажей";

    protected override string OpenProgressTitle => "Открытие планов этажей";
}
