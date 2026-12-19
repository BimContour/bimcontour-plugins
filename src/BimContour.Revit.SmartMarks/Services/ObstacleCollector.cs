using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;

namespace BimContour.Revit.SmartMarks.Services;

/// <summary>
///     Collects the visible model elements of a plan as obstacle rectangles. The view bounding box is a
///     conservative obstacle: a tag that does not touch it cannot cover the element. Floors, ceilings,
///     rooms, grids, levels and annotation are excluded because their boxes cover the whole plan; walls,
///     columns, furniture, plumbing and openings stay in, and furniture/plumbing stay in even when the
///     category is hidden on the view.
/// </summary>
public sealed class ObstacleCollector
{
    private static readonly HashSet<BuiltInCategory> ExcludedCategories = new()
    {
        BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Ceilings,
        BuiltInCategory.OST_Roofs,
        BuiltInCategory.OST_Rooms,
        BuiltInCategory.OST_RoomSeparationLines,
        BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_Levels,
        BuiltInCategory.OST_Lines,
        BuiltInCategory.OST_SketchLines,
        BuiltInCategory.OST_CLines,
        BuiltInCategory.OST_Viewers,
        BuiltInCategory.OST_Cameras,
        BuiltInCategory.OST_SectionBox,
        BuiltInCategory.OST_GenericModel,
        BuiltInCategory.OST_RvtLinks,
        BuiltInCategory.OST_DetailComponents,
        BuiltInCategory.OST_RevisionClouds
    };

    private static readonly HashSet<BuiltInCategory> ForcedCategories = new()
    {
        BuiltInCategory.OST_Furniture,
        BuiltInCategory.OST_PlumbingFixtures,
        BuiltInCategory.OST_Casework,
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Columns,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_StructuralFraming,
        BuiltInCategory.OST_Stairs,
        BuiltInCategory.OST_Ramps
    };

    /// <summary>
    ///     Collects the obstacles of the view. Tags whose ids are in <paramref name="tagsToMove" /> are
    ///     skipped: they will be moved by this run and must not block their own placement.
    /// </summary>
    public IReadOnlyList<TagObstacle> Collect(Document document, View view, ISet<long>? tagsToMove = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (view is null) throw new ArgumentNullException(nameof(view));

        var elements = document.CollectElements(view.Id)
            .WhereElementIsNotElementType()
            .ToElements();

        var result = new List<TagObstacle>();
        foreach (var element in elements)
        {
            try
            {
                if (element is Room) continue;
                if (element is RoomTag tag && tagsToMove is not null && tagsToMove.Contains(RevitUnits.ToLong(tag.Id)))
                    continue;

                var category = element.Category;
                if (category is null) continue;
                if (element is not RoomTag && category.CategoryType != CategoryType.Model) continue;

                var builtIn = RevitUnits.ToBuiltInCategory(category);
                var forced = ForcedCategories.Contains(builtIn);
                if (!forced && ExcludedCategories.Contains(builtIn)) continue;
                if (!forced && IsHidden(view, element)) continue;

                var box = element.get_BoundingBox(view) ?? (forced ? element.get_BoundingBox(null) : null);
                if (box is null) continue;

                var rect = RevitUnits.ToMillimetersRect(box);
                if (!rect.IsValid || rect.Area <= 0.0) continue;

                result.Add(new TagObstacle(
                    RevitUnits.ToLong(element.Id),
                    category.Name ?? builtIn.ToString(),
                    rect,
                    forced));
            }
            catch (Exception)
            {
                // An element whose visibility or geometry cannot be read is not an obstacle.
            }
        }

        return result;
    }

    /// <summary>
    ///     Returns the existing tags of <paramref name="typeId" /> keyed by the room id they mark. Only
    ///     visible host tags are returned; a tag that marks a linked room is not reused.
    /// </summary>
    public IReadOnlyDictionary<long, RoomTag> CollectExistingTags(Document document, View view, ElementId typeId)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (view is null) throw new ArgumentNullException(nameof(view));

        var tags = new FilteredElementCollector(document, view.Id)
            .OfCategory(BuiltInCategory.OST_RoomTags)
            .WhereElementIsNotElementType()
            .Cast<RoomTag>();

        var result = new Dictionary<long, RoomTag>();
        foreach (var tag in tags)
        {
            try
            {
                if (tag.GetTypeId() != typeId) continue;
                if (tag.IsHidden(view)) continue;

                Room? room;
                try
                {
                    room = tag.Room;
                }
                catch (Exception)
                {
                    continue;
                }

                if (room is null) continue;
                var roomId = RevitUnits.ToLong(room.Id);
                if (!result.ContainsKey(roomId)) result[roomId] = tag;
            }
            catch (Exception)
            {
                // A tag whose room cannot be read is left as an obstacle by Collect.
            }
        }

        return result;
    }

    private static bool IsHidden(View view, Element element)
    {
        var category = element.Category;
        if (category is not null)
        {
            try
            {
                if (view.GetCategoryHidden(category.Id)) return true;
            }
            catch (Exception)
            {
                // A category that cannot answer the visibility query is treated as visible.
            }
        }

        try
        {
            if (element.IsHidden(view)) return true;
        }
        catch (Exception)
        {
            // Some element kinds throw on IsHidden; the bbox test still filters them.
        }

        var worksetId = element.WorksetId;
        if (worksetId != WorksetId.InvalidWorksetId)
        {
            try
            {
                if (view.GetWorksetVisibility(worksetId) == WorksetVisibility.Hidden) return true;
            }
            catch (Exception)
            {
                // Workset visibility is unavailable for this view.
            }
        }

        return false;
    }
}
