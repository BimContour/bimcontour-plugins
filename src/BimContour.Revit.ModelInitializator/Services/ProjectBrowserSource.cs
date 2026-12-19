using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Lists the views and schedules of a document (the "project browser" of the save tab).
/// </summary>
public sealed class ProjectBrowserSource
{
    /// <summary>
    ///     Reads every non-template view, flagging which ones are schedules and to which
    ///     project-browser branch they belong.
    /// </summary>
    public IReadOnlyList<BrowserItem> ReadAll(Document document)
    {
        return document.CollectElements()
            .OfClass<View>()
            .Cast<View>()
            .Where(view => !view.IsTemplate)
            .Where(view => !IsRevisionSchedule(view))
            .Select(view => new BrowserItem(view.Id, view.Name, view is ViewSchedule, GroupOf(view)))
            .ToList();
    }

    /// <summary>
    ///     Collects the names of all views and view templates in the document, for conflict detection.
    ///     Templates share the view name space, so a loaded template that collides with an existing one
    ///     must go through the same conflict dialog.
    /// </summary>
    public IReadOnlyCollection<string> ExistingNames(Document document)
    {
        return document.CollectElements()
            .OfClass<View>()
            .Cast<View>()
            .Where(view => !IsRevisionSchedule(view))
            .Select(view => view.Name)
            .ToList();
    }

    private static bool IsRevisionSchedule(View view)
    {
        // Title-block revision schedules (e.g. "<Revision Schedule> 16") are view-specific and
        // cannot be transferred with CopyElements, so they must not appear in the save tree.
        return view is ViewSchedule { IsTitleblockRevisionSchedule: true };
    }

    private static string GroupOf(View view)
    {
        if (view is ViewSchedule) return "Спецификации";

        switch (view.ViewType)
        {
            case ViewType.FloorPlan: return "Планы этажей";
            case ViewType.CeilingPlan: return "Планы потолков";
            case ViewType.AreaPlan: return "Планы зон";
            case ViewType.EngineeringPlan: return "Инженерные планы";
            case ViewType.ThreeD: return "3D виды";
            case ViewType.Section: return "Разрезы";
            case ViewType.Elevation: return "Фасады";
            case ViewType.Legend: return "Легенды";
            case ViewType.DraftingView: return "Чертёжные виды";
            default: return "Прочие виды";
        }
    }
}

/// <summary>
///     A single entry of the project browser listing.
/// </summary>
public sealed class BrowserItem
{
    public BrowserItem(ElementId id, string name, bool isSchedule, string group)
    {
        Id = id;
        Name = name;
        IsSchedule = isSchedule;
        Group = group;
    }

    public ElementId Id { get; }

    public string Name { get; }

    public bool IsSchedule { get; }

    public string Group { get; }
}
