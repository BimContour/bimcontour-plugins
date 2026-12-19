using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.DuplicateFinder;

/// <summary>
///     «Поиск дублей» plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly
///     with Revit.
/// </summary>
[UsedImplicitly]
public class DuplicateFinderPlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.DuplicateFinder";

    /// <summary>
    ///     Localized plugin name, single-line: reused as the plugin window title.
    /// </summary>
    public static string DisplayName { get; private set; } = "Duplicate Finder";

    /// <summary>
    ///     Localized ribbon button label. DisplayName stays single-line: the window title bar reuses it.
    /// </summary>
    public static string RibbonButtonText { get; private set; } = "Duplicate Finder";

    private static readonly LocalizedText DisplayText = new("Поиск дублей", "Duplicate Finder");
    private static readonly LocalizedText ButtonText = new("Поиск\nдублей", "Find\nduplicates");
    private static readonly LocalizedText ToolTipText = new(
        "Ищет дубли элементов выбранных категорий: совпадающие габариты в пределах допуска и вложенные элементы по коду; умеет удалить выделенные дубли",
        "Finds duplicates of the selected categories: coincident boxes within a tolerance and nested elements by code; deletes selected duplicates");
    private static readonly LocalizedText DescriptionText = new(
        "Находит геометрические дубли элементов: экземпляры в выбранных категориях, габариты которых совпадают с допуском, и вложенные элементы с кодом родителя. Показывает их группами, выделяет в модели и удаляет выделенные дубли; если выбраны все строки группы, основной элемент остаётся. Изменения в модели — только по кнопке удаления.",
        "Finds geometric duplicates of elements: instances of the selected categories whose boxes coincide within a tolerance, and nested elements carrying the parent's code. Groups them, selects them in the model and deletes selected duplicates; when every row of a group is selected, its primary element stays. The model changes only by the delete command.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        DuplicateFinderManager.PersistGeometryIfShown();
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var isRussian = application.IsRussian();
        DisplayName = DisplayText.Resolve(isRussian);
        RibbonButtonText = ButtonText.Resolve(isRussian);

        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.Model.Resolve(isRussian));
        if (BimContourPanel.HasPushButton<StartupCommand>(panel)) return;

        var icons = RibbonIcons.For<StartupCommand>();
        panel.AddPushButton<StartupCommand>(RibbonButtonText)
            .SetImage(icons.Small)
            .SetLargeImage(icons.Large)
            .SetToolTip(ToolTipText.Resolve(isRussian))
            .SetLongDescription(DescriptionText.Resolve(isRussian));
    }
}
