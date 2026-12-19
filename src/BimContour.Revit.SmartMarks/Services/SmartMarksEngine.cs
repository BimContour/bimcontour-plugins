using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartMarks.Core;
using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;
using BimContour.Revit.SmartMarks.Core.Placement;
using BimContour.Revit.SmartMarks.Core.Results;
using BimContour.Revit.SmartMarks.Models;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.SmartMarks.Services;

/// <summary>
///     Runs one smart placement: reads the rooms, obstacles and tag size, calls the pure planner and,
///     when asked, writes the result into the model. All Revit reads and writes happen on the caller's
///     Revit thread; the window posts the work through the shared external-event executor.
/// </summary>
public sealed class SmartMarksEngine
{
    private const int LeaderRejectRetrySteps = 24;

    private readonly RoomCollector _roomCollector;
    private readonly ObstacleCollector _obstacleCollector;
    private readonly ViewBoundsResolver _viewBoundsResolver;
    private readonly SmartTagPlanner _planner = new();
    private readonly ILogger<SmartMarksEngine> _logger;

    /// <summary>Creates the engine.</summary>
    public SmartMarksEngine(
        RoomCollector roomCollector,
        ObstacleCollector obstacleCollector,
        ViewBoundsResolver viewBoundsResolver,
        ILogger<SmartMarksEngine> logger)
    {
        _roomCollector = roomCollector ?? throw new ArgumentNullException(nameof(roomCollector));
        _obstacleCollector = obstacleCollector ?? throw new ArgumentNullException(nameof(obstacleCollector));
        _viewBoundsResolver = viewBoundsResolver ?? throw new ArgumentNullException(nameof(viewBoundsResolver));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Runs the placement and returns the table result.</summary>
    public SmartMarksRunResult Run(
        UIApplication uiApplication,
        SmartMarksRequest request,
        Action<ProgressReport>? progress = null)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (request is null) throw new ArgumentNullException(nameof(request));

        var uiDocument = uiApplication.ActiveUIDocument
                         ?? throw new InvalidOperationException("Откройте документ, чтобы расставить марки.");
        var document = uiDocument.Document;
        if (document.ActiveView is not ViewPlan view)
            throw new InvalidOperationException("Марки расставляются на плане: откройте вид в плане.");

        var documentKey = DocumentIdentity.Key(document);
        progress?.Invoke(new ProgressReport("Сбор помещений…", 0, 1));

        var rooms = _roomCollector.Collect(document, view);
        if (rooms.Count == 0)
        {
            return new SmartMarksRunResult(
                TagPlacementReport.Create(Array.Empty<TagPlacement>()), documentKey, false);
        }

        var typeId = ResolveTagType(document, view, request.TagTypeId);
        if (typeId is null)
            throw new InvalidOperationException("В документе нет типов марок помещений (OST_RoomTags).");

        var roomIds = new HashSet<long>(rooms.Select(room => RevitUnits.ToLong(room.Room.Id)));
        var existingTags = _obstacleCollector.CollectExistingTags(document, view, typeId)
            .Where(pair => roomIds.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        var roomsToPlan = request.MoveExistingTags
            ? rooms
            : rooms.Where(room => !existingTags.ContainsKey(RevitUnits.ToLong(room.Room.Id))).ToList();
        if (roomsToPlan.Count == 0)
        {
            return new SmartMarksRunResult(
                TagPlacementReport.Create(Array.Empty<TagPlacement>()), documentKey, false);
        }

        var tagsToMove = request.MoveExistingTags
            ? new HashSet<long>(existingTags.Values.Select(tag => RevitUnits.ToLong(tag.Id)))
            : new HashSet<long>();

        var obstacles = _obstacleCollector.Collect(document, view, tagsToMove);
        var viewBounds = _viewBoundsResolver.Resolve(
            view, roomsToPlan.Select(room => room.Shape.Bounds).ToList());
        var options = request.Options.Normalize();

        Transaction? transaction = null;
        try
        {
            if (request.Apply)
            {
                transaction = new Transaction(document, SmartMarksDefaults.TransactionName);
                transaction.Start();
            }

            var footprint = MeasureFootprint(document, view, typeId, roomsToPlan[0], request.Apply);
            progress?.Invoke(new ProgressReport("Планирование мест…", 0, 1));

            var layout = _planner.Plan(
                roomsToPlan.Select(room => room.Shape).ToList(),
                obstacles,
                Array.Empty<PlanRect>(),
                footprint,
                options,
                viewBounds);

            if (request.Apply)
            {
                Apply(document, view, typeId, layout, existingTags, roomsToPlan, request, progress);
                transaction!.Commit();
            }

            return new SmartMarksRunResult(layout, documentKey, request.Apply);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "SmartMarks: не удалось расставить марки.");
            if (transaction is not null && transaction.GetStatus() == TransactionStatus.Started)
                transaction.RollBack();
            throw;
        }
    }

    private static ElementId? ResolveTagType(Document document, View view, ElementId? requested)
    {
        if (requested is not null && requested != ElementId.InvalidElementId &&
            document.GetElement(requested) is RoomTagType)
            return requested;

        var existing = new FilteredElementCollector(document, view.Id)
            .OfCategory(BuiltInCategory.OST_RoomTags)
            .WhereElementIsNotElementType()
            .Cast<RoomTag>()
            .FirstOrDefault();
        if (existing is not null) return existing.GetTypeId();

        var type = document.CollectElements()
            .OfClass<RoomTagType>()
            .ToElements()
            .Cast<RoomTagType>()
            .FirstOrDefault();
        return type?.Id;
    }

    private TagFootprint MeasureFootprint(
        Document document,
        View view,
        ElementId typeId,
        RoomSnapshot room,
        bool hasOuterTransaction)
    {
        Transaction? local = null;
        RoomTag? probe = null;
        if (!hasOuterTransaction)
        {
            local = new Transaction(document, "SmartMarks: замер марки");
            local.Start();
        }

        try
        {
            var anchor = room.Shape.Anchor;
            probe = document.Create.NewRoomTag(
                new LinkElementId(room.Room.Id),
                new UV(RevitUnits.ToFeet(anchor.X), RevitUnits.ToFeet(anchor.Y)),
                view.Id);

            if (probe.GetTypeId() != typeId)
            {
                try
                {
                    probe.ChangeTypeId(typeId);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception,
                        "SmartMarks: не удалось сменить тип марки на выбранный; оставлен тип по умолчанию.");
                }
            }

            document.Regenerate();
            var box = probe.get_BoundingBox(view);
            var head = probe.TagHeadPosition;
            var footprint = BuildFootprint(box, head);

            if (hasOuterTransaction)
            {
                document.Delete(probe.Id);
                document.Regenerate();
            }

            return footprint;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception,
                "SmartMarks: не удалось замерить габарит марки; используется габарит по умолчанию.");

            // Never leave the measuring tag behind in the run that will be committed.
            if (hasOuterTransaction && probe is not null)
            {
                try
                {
                    document.Delete(probe.Id);
                    document.Regenerate();
                }
                catch (Exception cleanupException)
                {
                    _logger.LogWarning(cleanupException, "SmartMarks: не удалось удалить временную марку.");
                }
            }

            return new TagFootprint(1_000.0, 400.0);
        }
        finally
        {
            if (local is not null && local.GetStatus() == TransactionStatus.Started)
                local.RollBack();
        }
    }

    private static TagFootprint BuildFootprint(BoundingBoxXYZ? box, XYZ head)
    {
        if (box is null) return new TagFootprint(1_000.0, 400.0);

        var width = RevitUnits.ToMillimeters(box.Max.X - box.Min.X);
        var height = RevitUnits.ToMillimeters(box.Max.Y - box.Min.Y);
        if (width < 50.0 || height < 50.0) return new TagFootprint(1_000.0, 400.0);

        var centerX = RevitUnits.ToMillimeters((box.Min.X + box.Max.X) / 2.0);
        var centerY = RevitUnits.ToMillimeters((box.Min.Y + box.Max.Y) / 2.0);
        var headX = RevitUnits.ToMillimeters(head.X);
        var headY = RevitUnits.ToMillimeters(head.Y);
        return new TagFootprint(width, height, centerX - headX, centerY - headY);
    }

    private void Apply(
        Document document,
        View view,
        ElementId typeId,
        TagLayoutResult layout,
        IReadOnlyDictionary<long, RoomTag> existingTags,
        IReadOnlyList<RoomSnapshot> rooms,
        SmartMarksRequest request,
        Action<ProgressReport>? progress)
    {
        var roomById = rooms.ToDictionary(room => RevitUnits.ToLong(room.Room.Id));
        var total = layout.Placements.Count;

        for (var index = 0; index < layout.Placements.Count; index++)
        {
            var placement = layout.Placements[index];
            progress?.Invoke(new ProgressReport(
                $"Расстановка марок: {index + 1} из {total}", index, total));

            if (placement.Kind == TagPlacementKind.Skipped) continue;
            if (!roomById.TryGetValue(placement.Room.ElementId, out var roomSnapshot)) continue;

            try
            {
                ApplyOne(document, view, typeId, placement, roomSnapshot, existingTags, request);
                if (placement.TagId == 0 && !request.CreateMissingTags)
                    layout.Rows[index].Note = "Марка не создана: создание отключено";
                layout.Rows[index].TagId = placement.TagId;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception,
                    $"SmartMarks: не удалось поставить марку помещения «{placement.Room.Number} {placement.Room.Name}».");
                layout.Rows[index].Note = "Не удалось поставить марку: " + exception.Message;
            }
        }
    }

    private void ApplyOne(
        Document document,
        View view,
        ElementId typeId,
        TagPlacement placement,
        RoomSnapshot room,
        IReadOnlyDictionary<long, RoomTag> existingTags,
        SmartMarksRequest request)
    {
        existingTags.TryGetValue(placement.Room.ElementId, out var tag);

        if (tag is null)
        {
            if (!request.CreateMissingTags) return;

            var anchor = placement.Room.Anchor;
            tag = document.Create.NewRoomTag(
                new LinkElementId(RevitUnits.ToElementId(placement.Room.ElementId)),
                new UV(RevitUnits.ToFeet(anchor.X), RevitUnits.ToFeet(anchor.Y)),
                view.Id);

            if (tag.GetTypeId() != typeId)
            {
                try
                {
                    tag.ChangeTypeId(typeId);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception,
                        "SmartMarks: не удалось сменить тип созданной марки; оставлен тип по умолчанию.");
                }
            }
        }
        else if (!request.MoveExistingTags)
        {
            // The tag stays where it is; the user only asked to place the missing ones.
            placement.TagId = RevitUnits.ToLong(tag.Id);
            return;
        }

        var outside = placement.Kind is TagPlacementKind.OutsideLeader
            or TagPlacementKind.OutsideWithoutLeader
            or TagPlacementKind.NeighborLeader;

        if (outside)
        {
            TrySetLeader(tag, true);
            MoveTo(document, tag, placement.Head);
            if (placement.Leader is not null) WriteLeader(tag, room, placement.Leader);
        }
        else
        {
            // A leaderless tag is free to move inside its room; drop a stale leader before the move so
            // the head cannot be pulled back to the old leader position.
            TrySetLeader(tag, false);
            MoveTo(document, tag, placement.Head);
        }

        placement.TagId = RevitUnits.ToLong(tag.Id);
    }

    private static void MoveTo(Document document, RoomTag tag, PlanPoint head)
    {
        var current = tag.TagHeadPosition;
        var target = RevitUnits.ToFeet(head, current.Z);
        var dx = target.X - current.X;
        var dy = target.Y - current.Y;
        if (dx * dx + dy * dy < 1e-8) return;

        // A leaderless room tag is bound to its room, so a head moved outside would snap back; the
        // caller enables the leader before this move for exactly that case.
        ElementTransformUtils.MoveElement(document, tag.Id, new XYZ(dx, dy, 0.0));
    }

    private void WriteLeader(RoomTag tag, RoomSnapshot room, LeaderPlan leader)
    {
        var z = tag.TagHeadPosition.Z;
        var end = RevitUnits.ToFeet(leader.End, z);
        var anchor = RevitUnits.ToFeet(room.Shape.Anchor, z);
        TryWriteLeaderEnd(tag, end, anchor);

        if (!leader.HasElbow) return;
        try
        {
            tag.LeaderElbow = RevitUnits.ToFeet(leader.Elbow, z);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "SmartMarks: не удалось записать сгиб выноски.");
        }
    }

    /// <summary>
    ///     Writes the computed end; if Revit rejects the point as outside the room (the plugin outline
    ///     can be wider than the real room body), walks the end toward the room anchor and takes the
    ///     first accepted point. The leader keeps its axis because the walk stays on the same line.
    /// </summary>
    private void TryWriteLeaderEnd(RoomTag tag, XYZ end, XYZ anchor)
    {
        if (TrySetLeaderEnd(tag, end)) return;

        for (var step = 1; step <= LeaderRejectRetrySteps; step++)
        {
            var t = step / (double)LeaderRejectRetrySteps;
            var point = new XYZ(
                end.X + (anchor.X - end.X) * t,
                end.Y + (anchor.Y - end.Y) * t,
                end.Z);
            if (TrySetLeaderEnd(tag, point))
            {
                _logger.LogInformation(
                    "SmartMarks: конец выноски отодвинут к центру помещения (шаг {Step}).", step);
                return;
            }
        }

        _logger.LogWarning(
            "SmartMarks: Revit не принял ни один конец выноски; оставлена выноска по умолчанию семейства.");
    }

    private static bool TrySetLeaderEnd(RoomTag tag, XYZ point)
    {
        try
        {
            tag.LeaderEnd = point;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void TrySetLeader(RoomTag tag, bool hasLeader)
    {
        if (tag.HasLeader == hasLeader) return;

        try
        {
            tag.HasLeader = hasLeader;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception,
                "SmartMarks: не удалось изменить состояние выноски марки.");
        }
    }
}
