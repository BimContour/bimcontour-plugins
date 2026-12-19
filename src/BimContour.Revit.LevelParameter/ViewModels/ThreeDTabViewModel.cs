using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     Represents the «3D» tab: one isometric 3D view per included level, with the chosen 3D template
///     (optional) and the level's isolation filter. Without a template the view is created like a
///     check view, with the filter only.
/// </summary>
public sealed class ThreeDTabViewModel : LevelViewsTabViewModel
{
    public ThreeDTabViewModel(
        RevitTaskExecutor revit,
        LevelViewService service,
        SetupTabViewModel setupTab,
        ProgressWindowService progress,
        ILogger<LevelViewsTabViewModel> logger)
        : base(revit, service, setupTab, progress, logger)
    {
        EmptyMessage = EmptyPlanMessage;
    }

    protected override LevelViewKind Kind => LevelViewKind.ThreeD;

    /// <summary>
    ///     The 3D tab behaves like the check views: without a template the view is still created,
    ///     carrying only the level's isolation filter.
    /// </summary>
    protected override bool TemplateRequired => false;

    protected override string NoTemplateHint =>
        "Шаблон не выбран — вид будет создан без шаблона, только с фильтром изоляции этажа.";

    public override string StepTitle => "Шаг 6. 3D-виды";

    protected override string EmptyPlanMessage =>
        "Отметьте уровни на вкладке «Настройка», чтобы увидеть 3D-виды.";

    protected override string NoDocumentMessage => "Откройте документ, чтобы увидеть 3D-виды.";

    protected override string CreateProgressTitle => "Создание 3D-видов";

    protected override string OpenProgressTitle => "Открытие 3D-видов";
}
