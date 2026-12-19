using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.WallByFace.Core.Faces;
using BimContour.Revit.WallByFace.Core.Results;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Builds regular walls outside the faces the wall <see cref="FaceRule" /> selects — the side of the
///     building or a side of the element's own local axes. A vertical wall cannot be created by face, so
///     a straight wall, a curtain panel or a wall-shaped generic model gets a normal wall standing on the
///     chosen big face: a basic wall's interior side lies on that face and its body goes outside it, and
///     a curtain wall is placed with its axis on that face. A cylindrical face (a curved wall, a curved
///     curtain panel) gives a curved wall standing on the arc of the face bottom edge. Faces of the same
///     plane or of the same cylinder become one continuous wall (openings of the source element are not
///     transferred). Must be called on the Revit thread.
/// </summary>
/// <remarks>
///     The engine keeps no Revit geometry between elements: creating the walls of an element commits a
///     transaction, and the commit regenerates the document, which invalidates every <c>Solid</c>,
///     <c>Face</c> and <c>Curve</c> read before it. The element geometry is therefore re-read right
///     before the element's own transaction and only plain values (points, normals, areas) are kept.
///     One element gives one wall: the main facade is chosen by <see cref="SideFacadeSelector" />, so the
///     returns of a cassette or the second leg of a corner piece do not add a wall of their own. The
///     requested side is either the side of the building or a side of the element's own local axes
///     (front, back, left, right — see <see cref="ElementLocalFrame" />).
/// </remarks>
public sealed class SideWallBuilder
{
    /// <summary>How far a coplanar face or a bottom edge may deviate from the group, in feet (2 mm).</summary>
    private const double CoplanarTolerance = 2.0 / 304.8;

    /// <summary>How far a bottom edge may deviate from the group bottom level, in feet (1 mm).</summary>
    private const double LevelTolerance = 1.0 / 304.8;

    /// <summary>The smallest dot product of two normals that still counts as the same plane.</summary>
    private const double NormalDotTolerance = 0.9999;

    /// <summary>
    ///     The smallest vertical component of a cylindrical face axis that still counts as a vertical
    ///     cylinder: only a vertical cylinder gives a vertical curved wall. The tolerance is deliberate:
    ///     a slightly tilted cylinder is rejected by the arc check of its bottom edge.
    /// </summary>
    private const double CylinderAxisVerticalDot = 0.99;

    /// <summary>One square metre in square feet: Revit face areas are square feet.</summary>
    private const double SquareFeetToSquareMeters = 0.09290304;

    /// <summary>
    ///     How far past the inner side of a wall the side reference point is placed, in feet: the point
    ///     has to clear the wall's own thickness whatever its location line is.
    /// </summary>
    private const double SideReferenceMarginFeet = 1.0;

    private readonly ProgressWindowService _progress;
    private readonly ILogger<SideWallBuilder> _logger;

    /// <summary>Creates the side-wall engine.</summary>
    /// <param name="progress">The progress window shown while the walls are built.</param>
    /// <param name="logger">The plugin log.</param>
    public SideWallBuilder(ProgressWindowService progress, ILogger<SideWallBuilder> logger)
    {
        _progress = progress;
        _logger = logger;
    }

    /// <summary>
    ///     Builds the walls of the collected elements and returns the result rows. The rows are already
    ///     filled with the element metadata; this method sets the statuses, wall ids, areas and messages.
    ///     All walls of the run are created inside the single run transaction, so the model receives them
    ///     in one step; a failure of one element is reported in its row and keeps the walls of the others.
    /// </summary>
    /// <param name="document">The document to build in.</param>
    /// <param name="sources">The collected elements with their solids, already read on the Revit thread.</param>
    /// <param name="rows">The result rows, one per collected element, in the filter order.</param>
    /// <param name="rule">The wall face rule: the requested side, the minimum face area and the angle.</param>
    /// <param name="wallType">The wall type the new walls get.</param>
    /// <param name="level">The level the new walls are based on.</param>
    internal IReadOnlyList<BuildRow> Build(
        Document document,
        IReadOnlyList<SourceElementInfo> sources,
        IReadOnlyList<BuildRow> rows,
        FaceRule rule,
        WallType wallType,
        Level level)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (rows is null) throw new ArgumentNullException(nameof(rows));
        if (rule is null) throw new ArgumentNullException(nameof(rule));
        if (wallType is null) throw new ArgumentNullException(nameof(wallType));
        if (level is null) throw new ArgumentNullException(nameof(level));

        // The building side is one for the whole run: the centre of the bound of all collected solids.
        var buildingCenter = GetBuildingCenter(sources);
        var processed = 0;
        foreach (var source in sources)
        {
            processed++;
            _progress.Report(
                "Элемент " + processed + " из " + sources.Count + ": " + source.Name,
                processed,
                sources.Count);

            var row = rows.FirstOrDefault(candidate => candidate.ElementId == source.ElementId);
            if (row is null || row.Status == BuildStatus.Skipped) continue;

            try
            {
                BuildElement(document, source, row, rule, wallType, level, buildingCenter);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "WallByFace: side walls of element {ElementId} were not built.", source.ElementId);
                row.Status = BuildStatus.Error;
                row.Message = exception.Message;
            }
        }

        return rows;
    }

    /// <summary>
    ///     Builds the wall of one element in a single transaction. The element gives at most one wall:
    ///     the main facade wins (see <see cref="SideFacadeSelector" />), the other big faces of the same
    ///     element are fallbacks for a facade the wall cannot follow.
    /// </summary>
    private void BuildElement(
        Document document,
        SourceElementInfo source,
        BuildRow row,
        FaceRule rule,
        WallType wallType,
        Level level,
        XYZ buildingCenter)
    {
        // The element-side modes need the element's own local axes; a horizontal element (a lying
        // panel) has no four vertical sides to choose from.
        var localFrame = rule.IsLocalMode ? ElementLocalFrame.TryCreate(source.Element) : null;
        if (rule.IsLocalMode && localFrame is null)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = "Нет локальной системы координат элемента (ось +Y не горизонтальна)";
            return;
        }

        // Solid and Face objects are valid only until the document regenerates, and the walls of every
        // previous element were committed in this run: the geometry cached at collection time is stale
        // by now. Re-read the element geometry on the Revit thread right before its own transaction —
        // otherwise every element after the first fails with a native «external component has thrown an
        // exception» while reading the stale solid.
        IReadOnlyList<Solid> solids;
        try
        {
            solids = SolidReader.ReadElementSolids(source.Element);
        }
        catch (Exception exception)
        {
            // One element with unreadable geometry must not stop the run of the other elements.
            _logger.LogWarning(exception, "WallByFace: не удалось перечитать геометрию элемента {ElementId}.", source.ElementId);
            row.Status = BuildStatus.Skipped;
            row.Message = "Геометрия элемента недоступна";
            return;
        }

        // The building-side modes measure the side from a reference point: a wall gives its own inner
        // side, any other element the centre of the bounds of the selection (see GetSideReference).
        // Without the per-wall reference the centre of a selection that does not enclose one contour —
        // several pits, an L-shaped pit or a part of the contour — falls outside the building and the
        // chosen «interior» face turns out to be the outer one.
        var sideReference = GetSideReference(source.Element, buildingCenter);
        var selection = SelectFaces(solids, rule, sideReference, localFrame);
        if (selection.Faces.Count == 0)
        {
            row.Status = BuildStatus.Skipped;
            row.Message = selection.Reason;
            return;
        }

        var groups = GroupFaces(selection.Faces);

        // An element may contribute several big faces looking at the requested side (the returns of a
        // cassette, a second leg of a corner piece, the frame of an opening sash). Only the main facade
        // becomes the wall: the rest are fallbacks for a facade the wall cannot follow. Otherwise one
        // element gives a pair of walls at a corner.
        var facades = groups
            .Select(group => new SideFacadeCandidate(group.AreaSquareMeters, group.MaxSideDot))
            .ToList();
        var facadeOrder = SideFacadeSelector.Rank(facades);

        var wallIds = new List<long>();
        var area = 0.0;
        string? firstFailure = null;

        foreach (var index in facadeOrder)
        {
            var group = groups[index];
            try
            {
                var wall = CreateGroupWall(document, group, wallType, level, out var reason);
                if (wall is null)
                {
                    firstFailure ??= reason;
                    continue;
                }

                wallIds.Add(ElementIdCompat.ToLong(wall.Id));
                area += group.AreaSquareMeters;
                break;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException exception)
            {
                firstFailure ??= exception.Message;
                _logger.LogWarning(exception, "WallByFace: a face group of element {ElementId} did not become a wall.", source.ElementId);
            }
        }

        row.CreatedIds.AddRange(wallIds);
        row.AreaSquareMeters = Math.Round(area, 4);

        if (wallIds.Count > 0)
        {
            row.Status = BuildStatus.Built;
            return;
        }

        row.Status = BuildStatus.Skipped;
        row.Message = firstFailure ?? "Нет подходящей нижней кромки грани";
    }

    /// <summary>
    ///     Selects the vertical faces of the element that look at the requested side — the side of the
    ///     building or the side of the element's own local axes — and reports why no face was selected
    ///     when there is none. Both flat faces and cylindrical faces with a vertical axis are accepted:
    ///     a straight wall stands on a flat face, a curved wall on the circular bottom edge of a
    ///     cylindrical one.
    /// </summary>
    /// <param name="sideReference">
    ///     The point the building-side modes measure the side from: the inner side of the wall itself for
    ///     a wall source (see <see cref="GetSideReference" />) or the centre of the bounds of the
    ///     selection for any other element.
    /// </param>
    private static FaceSelection SelectFaces(
        IReadOnlyList<Solid> solids,
        FaceRule rule,
        XYZ sideReference,
        ElementLocalFrame? localFrame)
    {
        var faces = new List<SelectedFace>();
        var hasVerticalWallFace = false;
        var hasFaceOfTheRequestedSide = false;
        var hasBigEnoughFace = false;
        var hasLargeEnoughArea = false;

        foreach (var solid in solids)
        {
            var largestArea = 0.0;
            foreach (Face face in solid.Faces)
            {
                if (face.Area > largestArea) largestArea = face.Area;
            }

            if (largestArea <= 0) continue;

            foreach (Face face in solid.Faces)
            {
                // The wall modes build one straight or circular vertical wall: a flat face or a
                // cylindrical face with a vertical axis. Other surfaces (double curvature, a slanted
                // cone) have no horizontal or circular bottom edge to stand the wall on.
                var cylinder = face as CylindricalFace;
                if (face is not PlanarFace && cylinder is null) continue;

                var uvCenter = GetCenter(face);
                var center = face.Evaluate(uvCenter);
                var normal = face.ComputeNormal(uvCenter);
                var length = normal.GetLength();
                if (length < 1e-9) continue;

                if (Math.Abs(normal.Z) / length > FaceRule.MaximumSideNormalZ) continue;

                XYZ? circleCenter = null;
                var radius = 0.0;
                if (cylinder is not null && !TryReadCylinder(cylinder, center, out circleCenter, out radius)) continue;

                hasVerticalWallFace = true;

                var areaSquareMeters = face.Area * SquareFeetToSquareMeters;
                var sizeShare = face.Area / largestArea;

                // Compare the alignment of the faces, not their distance from the reference point: the
                // raw dot product of the normal and the offset grows with that distance, so a narrow
                // return far from the building centre outranked the main facade of a row of facade
                // panels along a long building. The direction cosine keeps the comparison scale-free;
                // the sign — which side the face looks at — is the same as the raw dot.
                var offset = center.Subtract(sideReference);
                var referenceDistance = offset.GetLength();
                var buildingSideDot = referenceDistance > 1e-9
                    ? normal.DotProduct(offset) / (referenceDistance * length)
                    : 0;
                var localFrontDot = localFrame is null ? 0 : normal.DotProduct(localFrame.Front);
                var localRightDot = localFrame is null ? 0 : normal.DotProduct(localFrame.Right);
                var sideDot = rule.IsLocalMode
                    ? RequestedLocalDot(rule, localFrontDot, localRightDot)
                    : buildingSideDot;

                // The checks of the core rule are tracked here as well: the row tells the user which
                // one rejected the element instead of a bare "no face".
                var requestedSide = rule.IsLocalMode
                    ? sideDot >= FaceRule.LocalAxisMinimumDot
                    : Math.Abs(sideDot) > 1e-9 && (rule.Mode == FaceMode.Exterior ? sideDot > 0 : sideDot < 0);
                if (requestedSide) hasFaceOfTheRequestedSide = true;
                if (requestedSide && sizeShare >= FaceRule.MinimumSizeShare) hasBigEnoughFace = true;
                if (requestedSide && areaSquareMeters >= rule.MinAreaSquareMeters) hasLargeEnoughArea = true;

                var candidate = new FaceCandidate(
                    areaSquareMeters,
                    normal.X,
                    normal.Y,
                    normal.Z,
                    buildingSideDot,
                    sizeShare,
                    localFrontDot,
                    localRightDot);

                if (!FaceSelector.IsSelected(candidate, rule)) continue;

                faces.Add(new SelectedFace(
                    normal,
                    center,
                    areaSquareMeters,
                    sideDot,
                    ReadFaceExtents(face),
                    circleCenter,
                    radius));
            }
        }

        if (faces.Count > 0) return new FaceSelection(faces, string.Empty);

        return new FaceSelection(
            faces,
            GetSkipReason(rule, hasVerticalWallFace, hasFaceOfTheRequestedSide, hasBigEnoughFace, hasLargeEnoughArea));
    }

    /// <summary>
    ///     Reads the circle a cylindrical face lies on: the axis must be vertical (the side modes build
    ///     a vertical wall) and the circle is the horizontal section of the cylinder through the face
    ///     centre. The circle centre Z is filled in later, when the group bottom level is known.
    /// </summary>
    private static bool TryReadCylinder(
        CylindricalFace face,
        XYZ point,
        out XYZ? circleCenter,
        out double radius)
    {
        circleCenter = null;
        radius = 0;

        var axis = face.Axis;
        var axisLength = axis.GetLength();
        if (axisLength < 1e-9) return false;
        if (Math.Abs(axis.Z) / axisLength < CylinderAxisVerticalDot) return false;

        var origin = face.Origin;
        var dx = point.X - origin.X;
        var dy = point.Y - origin.Y;
        radius = Math.Sqrt(dx * dx + dy * dy);
        if (radius <= LevelTolerance) return false;

        circleCenter = new XYZ(origin.X, origin.Y, 0);
        return true;
    }

    /// <summary>
    ///     The dot product of the face normal and the local axis of the requested element side:
    ///     positive when the face looks along that side.
    /// </summary>
    private static double RequestedLocalDot(FaceRule rule, double frontDot, double rightDot) => rule.Mode switch
    {
        FaceMode.Front => frontDot,
        FaceMode.Back => -frontDot,
        FaceMode.Right => rightDot,
        FaceMode.Left => -rightDot,
        _ => 0
    };

    /// <summary>Explains why the rule selected no face of the element.</summary>
    private static string GetSkipReason(
        FaceRule rule,
        bool hasVerticalWallFace,
        bool hasFaceOfTheRequestedSide,
        bool hasBigEnoughFace,
        bool hasLargeEnoughArea)
    {
        var sideReason = rule.Mode switch
        {
            FaceMode.Exterior => "Нет грани наружной стороны",
            FaceMode.Interior => "Нет грани внутренней стороны",
            FaceMode.Front => "Нет грани спереди (нет грани вдоль локальной оси +Y)",
            FaceMode.Back => "Нет грани сзади (нет грани вдоль локальной оси −Y)",
            FaceMode.Right => "Нет грани справа (нет грани вдоль локальной оси +X)",
            FaceMode.Left => "Нет грани слева (нет грани вдоль локальной оси −X)",
            _ => "Нет подходящей грани"
        };

        if (!hasVerticalWallFace) return "Нет плоской или цилиндрической вертикальной грани (наклонные — направление нормали)";
        if (!hasFaceOfTheRequestedSide) return sideReason;
        if (!hasBigEnoughFace) return "Грань меньше остальных граней элемента";
        if (!hasLargeEnoughArea) return "Грань меньше минимальной площади";
        return sideReason;
    }

    /// <summary>
    ///     Glues the selected faces that lie on one surface: a wall with an opening spans several solids
    ///     or faces on the same plane, a curved wall spans the arcs of one cylinder, and each group has
    ///     to become one continuous wall.
    /// </summary>
    private static List<FaceGroup> GroupFaces(IReadOnlyList<SelectedFace> faces)
    {
        var groups = new List<FaceGroup>();

        foreach (var face in faces)
        {
            FaceGroup? group = null;
            foreach (var candidate in groups)
            {
                if (!candidate.Matches(face)) continue;

                group = candidate;
                break;
            }

            if (group is null)
            {
                group = new FaceGroup(face);
                groups.Add(group);
            }

            group.Add(face);
        }

        return groups;
    }

    /// <summary>
    ///     Creates one regular wall outside the face group. A flat group gives a straight wall, a
    ///     cylindrical group a curved one; both stand on the bottom edge of the group, shifted by half
    ///     the wall width along the face normal, so the interior side of the wall lies on the face and
    ///     the body goes outside it.
    /// </summary>
    private Wall? CreateGroupWall(Document document, FaceGroup group, WallType wallType, Level level, out string? reason)
    {
        reason = null;

        var height = group.MaxZ - group.MinZ;
        if (height <= LevelTolerance)
        {
            reason = "Нулевая высота грани";
            return null;
        }

        // A stepped bottom cannot become one straight or curved wall base.
        if (group.MaxFaceMinZ - group.MinZ > LevelTolerance)
        {
            reason = "Сложная нижняя кромка грани";
            return null;
        }

        var bottomEdges = new List<FaceEdge>();
        foreach (var face in group.Faces)
        {
            foreach (var edge in face.Edges)
            {
                if (edge.LiesAt(group.MinZ, LevelTolerance)) bottomEdges.Add(edge);
            }
        }

        if (bottomEdges.Count == 0)
        {
            reason = "Нет подходящей нижней кромки грани";
            return null;
        }

        return group.IsCurved
            ? CreateCurvedGroupWall(document, group, bottomEdges, wallType, level, height, out reason)
            : CreateStraightGroupWall(document, group, bottomEdges, wallType, level, height, out reason);
    }

    /// <summary>
    ///     The distance from the face to the wall axis: half the width for a basic wall whose interior
    ///     side is placed on the face, and zero for a curtain wall whose axis is placed on the face.
    /// </summary>
    private static double GetAxisOffset(WallType wallType) =>
        wallType.Kind == WallKind.Curtain ? 0.0 : wallType.Width / 2.0;

    /// <summary>
    ///     Creates one straight wall standing outside a flat group: the location line is the group's
    ///     bottom edge shifted by half the wall width along the face normal.
    /// </summary>
    private Wall? CreateStraightGroupWall(
        Document document,
        FaceGroup group,
        IReadOnlyList<FaceEdge> bottomEdges,
        WallType wallType,
        Level level,
        double height,
        out string? reason)
    {
        reason = null;

        // A curved bottom edge is not one straight line: do not guess the wall base.
        foreach (var edge in bottomEdges)
        {
            if (edge.IsLine) continue;

            reason = "Сложная нижняя кромка грани";
            return null;
        }

        // The bottom edge direction is horizontal and perpendicular to the face normal; the group is
        // coplanar, so every bottom edge at the group bottom level lies on the same line.
        var direction = group.Normal.CrossProduct(XYZ.BasisZ);
        if (direction.GetLength() < 1e-9)
        {
            reason = "Нет подходящей грани";
            return null;
        }

        direction = direction.Normalize();

        var minAlong = double.MaxValue;
        var maxAlong = double.MinValue;
        XYZ? anchor = null;
        foreach (var edge in bottomEdges)
        {
            for (var index = 0; index < 2; index++)
            {
                var point = index == 0 ? edge.Start : edge.End;
                var along = point.DotProduct(direction);
                minAlong = Math.Min(minAlong, along);
                maxAlong = Math.Max(maxAlong, along);
                anchor ??= point;
            }
        }

        if (anchor is null || maxAlong - minAlong <= LevelTolerance)
        {
            reason = "Нет подходящей нижней кромки грани";
            return null;
        }

        var anchorAlong = anchor.DotProduct(direction);
        var baseStart = new XYZ(
            anchor.X + direction.X * (minAlong - anchorAlong),
            anchor.Y + direction.Y * (minAlong - anchorAlong),
            group.MinZ);
        var baseEnd = new XYZ(
            anchor.X + direction.X * (maxAlong - anchorAlong),
            anchor.Y + direction.Y * (maxAlong - anchorAlong),
            group.MinZ);

        // The body of a basic wall is symmetric around its location line (Wall Centerline): shifting
        // the line by half the wall width along the face normal puts the wall's interior side onto
        // the face. A curtain wall is placed with its axis on the chosen face.
        var shift = group.Normal.Multiply(GetAxisOffset(wallType));
        var lineStart = baseStart.Add(shift);
        var lineEnd = baseEnd.Add(shift);
        if (lineStart.DistanceTo(lineEnd) <= LevelTolerance)
        {
            reason = "Нет подходящей нижней кромки грани";
            return null;
        }

        return CreateOrientedWall(
            document,
            Line.CreateBound(lineStart, lineEnd),
            wallType,
            level,
            height,
            // Wall.Create measures the base offset from the level's project elevation, the internal
            // coordinate space the face bounds are read in; Level.Elevation is relative to the project
            // base point and shifts every wall when the base point is displaced (e.g. A).
            group.MinZ - level.ProjectElevation,
            group.Normal,
            out reason);
    }

    /// <summary>
    ///     Creates one curved wall standing outside a cylindrical group: the location arc is the group's
    ///     bottom arc offset by half the wall width along the radial face normal, so the wall follows the
    ///     curved face and its body goes outside it.
    /// </summary>
    private Wall? CreateCurvedGroupWall(
        Document document,
        FaceGroup group,
        IReadOnlyList<FaceEdge> bottomEdges,
        WallType wallType,
        Level level,
        double height,
        out string? reason)
    {
        reason = null;

        var circleCenter = group.CircleCenter!;
        var segments = new List<ArcSegment>(bottomEdges.Count);
        XYZ? faceSidePoint = null;

        foreach (var edge in bottomEdges)
        {
            // The wall base is one horizontal arc: only a circular bottom edge of the same cylinder can
            // become it. A slanted cut or a spline has no such arc.
            if (!edge.IsArc || edge.ArcCenter is null || edge.ArcMiddle is null)
            {
                reason = "Сложная нижняя кромка грани";
                return null;
            }

            if (Math.Abs(edge.ArcCenter.Z - group.MinZ) > LevelTolerance
                || Math.Abs(edge.Radius - group.Radius) > CoplanarTolerance
                || !LiesOnCircle(edge.Start, circleCenter, group.Radius)
                || !LiesOnCircle(edge.End, circleCenter, group.Radius))
            {
                reason = "Сложная нижняя кромка грани";
                return null;
            }

            segments.Add(new ArcSegment(
                AngleAround(circleCenter, edge.Start),
                AngleAround(circleCenter, edge.ArcMiddle),
                AngleAround(circleCenter, edge.End)));
            faceSidePoint ??= edge.ArcMiddle;
        }

        if (faceSidePoint is null || !ArcSpanSelector.TryCover(segments, out var span))
        {
            reason = "Сложная нижняя кромка грани";
            return null;
        }

        // The body of the new wall goes to the side the face normal points at: the location arc is
        // offset from the face radius either outwards or inwards of the cylinder axis.
        var radialX = faceSidePoint.X - circleCenter.X;
        var radialY = faceSidePoint.Y - circleCenter.Y;
        var radialLength = Math.Sqrt(radialX * radialX + radialY * radialY);
        if (radialLength < LevelTolerance)
        {
            reason = "Сложная нижняя кромка грани";
            return null;
        }

        // The body of a basic wall spans the location arc ± half the wall width: the location arc must
        // not collapse onto the cylinder axis, so the arc of a wall placed on the inner side of the
        // face must stay farther from the axis than the wall is thick. A curtain wall axis is placed on
        // the face; the same check keeps its width from crossing the cylinder axis.
        var side = group.Normal.DotProduct(new XYZ(radialX / radialLength, radialY / radialLength, 0)) >= 0 ? 1.0 : -1.0;
        var locationRadius = group.Radius + side * GetAxisOffset(wallType);
        if (locationRadius <= wallType.Width / 2.0 + LevelTolerance)
        {
            reason = "Радиус грани слишком мал для толщины стены";
            return null;
        }

        var center = new XYZ(circleCenter.X, circleCenter.Y, group.MinZ);
        var yAxis = span.CounterClockwise ? XYZ.BasisY : -XYZ.BasisY;

        Arc curve;
        try
        {
            curve = Arc.Create(center, locationRadius, span.StartAngleRadians, span.EndAngleRadians, XYZ.BasisX, yAxis);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException exception)
        {
            reason = exception.Message;
            return null;
        }

        // The exterior side of a curved wall has no single normal: it is the radial direction at the
        // start of its location arc, signed by the side the source face normal points at.
        var start = curve.GetEndPoint(0);
        var desired = new XYZ(
            (start.X - center.X) / locationRadius * side,
            (start.Y - center.Y) / locationRadius * side,
            0);

        return CreateOrientedWall(
            document,
            curve,
            wallType,
            level,
            height,
            group.MinZ - level.ProjectElevation,
            desired,
            out reason);
    }

    /// <summary>
    ///     Creates the wall and puts its exterior side along <paramref name="desired" />. A basic wall takes
    ///     the side from the creation flag; <see cref="Wall.Flip" /> is not used because in Revit 2022 it
    ///     moves the wall by its width. A curtain wall takes the side from the direction of its location
    ///     curve: the flag and <see cref="Wall.Flip" /> leave its orientation unchanged in Revit 2022, so
    ///     the wall is recreated on the reversed curve.
    /// </summary>
    private Wall? CreateOrientedWall(
        Document document,
        Curve curve,
        WallType wallType,
        Level level,
        double height,
        double offset,
        XYZ desired,
        out string? reason)
    {
        reason = null;

        var flip = InitialOrientation(curve).DotProduct(desired) < 0;
        Wall? wall = null;
        try
        {
            wall = Wall.Create(document, curve, wallType.Id, level.Id, height, offset, flip, false);
            if (wall is null)
            {
                reason = "Стена не создана";
                return null;
            }

            // Wall.Orientation reads the wall faces, so the new wall has to be regenerated first: inside
            // an open transaction Revit throws "Can not get face for the specified Wall object" otherwise.
            document.Regenerate();
            if (wall.Orientation.DotProduct(desired) >= 0) return wall;

            // A curtain wall takes its exterior side from the location curve direction: in Revit 2022
            // the flip argument leaves its orientation unchanged, so the wall is recreated on the
            // reversed curve. A basic wall accepts the opposite flip flag; another Revit version may
            // use another creation convention. Wall.Flip is not used: it moves the wall.
            document.Delete(wall.Id);
            wall = wallType.Kind == WallKind.Curtain
                ? Wall.Create(document, curve.CreateReversed(), wallType.Id, level.Id, height, offset, flip, false)
                : Wall.Create(document, curve, wallType.Id, level.Id, height, offset, !flip, false);
            if (wall is null)
            {
                reason = "Стена не создана";
                return null;
            }

            document.Regenerate();
            if (wall.Orientation.DotProduct(desired) >= 0) return wall;

            DeleteWallQuietly(document, wall);
            reason = "Ориентация стены не совпала с нормалью грани";
            return null;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException exception)
        {
            // Do not leave a wall that the row does not report.
            if (wall is { IsValidObject: true }) DeleteWallQuietly(document, wall);
            reason = exception.Message;
            return null;
        }
    }

    /// <summary>
    ///     The direction the exterior side of a basic wall created with <c>flip = false</c> looks along: the
    ///     left side of a straight location line (<c>up × direction</c>), and on a curved wall the
    ///     radial direction at the start of the arc — inwards for a counter-clockwise arc, outwards for
    ///     a clockwise one. Walls drawn clockwise look outward, so this is the same convention. A curtain
    ///     wall in Revit 2022 follows the location curve direction instead (the flip argument is ignored).
    /// </summary>
    private static XYZ InitialOrientation(Curve curve)
    {
        if (curve is Arc arc)
        {
            var start = arc.GetEndPoint(0);
            var radial = new XYZ(start.X - arc.Center.X, start.Y - arc.Center.Y, 0);
            var length = radial.GetLength();
            if (length < 1e-9) return XYZ.Zero;

            radial = new XYZ(radial.X / length, radial.Y / length, 0);
            return arc.Normal.Z >= 0 ? -radial : radial;
        }

        var direction = curve.GetEndPoint(1).Subtract(curve.GetEndPoint(0));
        var directionLength = direction.GetLength();
        if (directionLength < 1e-9) return XYZ.Zero;

        direction = new XYZ(direction.X / directionLength, direction.Y / directionLength, 0);
        return new XYZ(-direction.Y, direction.X, 0);
    }

    /// <summary>The angle of a point around the horizontal circle center, in radians.</summary>
    private static double AngleAround(XYZ center, XYZ point) => Math.Atan2(point.Y - center.Y, point.X - center.X);

    /// <summary>Tells whether a point lies on the horizontal circle within the coplanar tolerance.</summary>
    private static bool LiesOnCircle(XYZ point, XYZ center, double radius)
    {
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        return Math.Abs(Math.Sqrt(dx * dx + dy * dy) - radius) <= CoplanarTolerance;
    }

    /// <summary>
    ///     Removes a wall the row does not report. A failed removal is logged: the wall is still in the
    ///     model, and Revit reports it to the user on the next operation.
    /// </summary>
    private void DeleteWallQuietly(Document document, Wall wall)
    {
        try
        {
            document.Delete(wall.Id);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException exception)
        {
            _logger.LogWarning(exception, "WallByFace: a wall of a failed face group was not removed.");
        }
    }

    /// <summary>The centre of the bounds of all collected solids: the building side reference point.</summary>
    private static XYZ GetBuildingCenter(IReadOnlyList<SourceElementInfo> sources)
    {
        var min = new XYZ(double.MaxValue, double.MaxValue, double.MaxValue);
        var max = new XYZ(double.MinValue, double.MinValue, double.MinValue);
        var found = false;

        foreach (var source in sources)
        {
            foreach (var bounds in source.SolidBounds)
            {
                found = true;
                min = new XYZ(
                    Math.Min(min.X, bounds.Min.X),
                    Math.Min(min.Y, bounds.Min.Y),
                    Math.Min(min.Z, bounds.Min.Z));
                max = new XYZ(
                    Math.Max(max.X, bounds.Max.X),
                    Math.Max(max.Y, bounds.Max.Y),
                    Math.Max(max.Z, bounds.Max.Z));
            }
        }

        if (!found) return XYZ.Zero;

        return new XYZ((min.X + max.X) / 2.0, (min.Y + max.Y) / 2.0, (min.Z + max.Z) / 2.0);
    }

    /// <summary>
    ///     The point the building-side modes measure «наружная/внутренняя» from. A wall gives its own
    ///     inner side: the wall knows which of its two big faces is the exterior one
    ///     (<see cref="Wall.Orientation" />), so the side holds when the selected walls do not enclose a
    ///     single contour — several pits, an L-shaped pit or only a part of the contour put the centre of
    ///     the bounds outside the building and the «interior» face turns out to be the outer one. Any
    ///     other element (a panel, a family instance, a generic model) keeps the centre of the bounds.
    /// </summary>
    private static XYZ GetSideReference(Element element, XYZ buildingCenter)
    {
        if (element is not Wall wall) return buildingCenter;
        if (wall.Location is not LocationCurve location || location.Curve is null) return buildingCenter;

        var orientation = wall.Orientation;
        var horizontal = new XYZ(orientation.X, orientation.Y, 0);
        var length = horizontal.GetLength();
        if (length < 1e-9) return buildingCenter;
        orientation = horizontal.Multiply(1.0 / length);

        var curve = location.Curve;
        var mid = curve.Evaluate(0.5, true);
        // A step longer than the wall is thick: the reference has to lie past the inner face and past
        // the location line, whose position inside the thickness depends on the wall's location line.
        var margin = wall.Width + SideReferenceMarginFeet;
        if (curve is Arc arc)
        {
            var radial = new XYZ(mid.X - arc.Center.X, mid.Y - arc.Center.Y, 0);
            var radialLength = radial.GetLength();
            if (radialLength > 1e-9)
            {
                radial = radial.Multiply(1.0 / radialLength);

                // The exterior side looks away from the arc centre: the building is inside the arc, and
                // the arc centre is the point on its inner side.
                if (orientation.DotProduct(radial) > 0) return new XYZ(arc.Center.X, arc.Center.Y, mid.Z);

                // The exterior side looks to the arc centre: the building is outside the arc, so the
                // point on its inner side lies radially outwards of the wall.
                return mid.Add(radial.Multiply(margin));
            }
        }

        // The inner side is the one opposite to the exterior side.
        return mid.Subtract(orientation.Multiply(margin));
    }

    /// <summary>The centre of the face in its own UV coordinates.</summary>
    private static UV GetCenter(Face face)
    {
        var bounds = face.GetBoundingBox();
        return new UV((bounds.Min.U + bounds.Max.U) / 2.0, (bounds.Min.V + bounds.Max.V) / 2.0);
    }

    /// <summary>
    ///     Reads the world Z range of a face and its edges as plain endpoints. Only plain values are
    ///     kept: a <see cref="Curve" /> — and the <see cref="Face" /> it belongs to — is invalidated by
    ///     the next document regeneration, and creating the group wall regenerates the document.
    /// </summary>
    private static FaceExtents ReadFaceExtents(Face face)
    {
        var edges = new List<FaceEdge>();
        var minZ = double.MaxValue;
        var maxZ = double.MinValue;

        foreach (var loop in face.GetEdgesAsCurveLoops())
        {
            foreach (var curve in loop)
            {
                // Tessellate for the Z range: the lowest point of a face may sit on an arc apex, not
                // only on an edge endpoint.
                foreach (var point in curve.Tessellate())
                {
                    minZ = Math.Min(minZ, point.Z);
                    maxZ = Math.Max(maxZ, point.Z);
                }

                var arc = curve as Arc;
                edges.Add(new FaceEdge(
                    curve is Line,
                    arc is not null,
                    curve.GetEndPoint(0),
                    curve.GetEndPoint(1),
                    arc?.Center,
                    arc is null ? null : arc.Evaluate(0.5, true),
                    arc?.Radius ?? 0));
            }
        }

        return new FaceExtents(minZ, maxZ, edges);
    }

    /// <summary>One selected vertical face — flat or cylindrical — with the plain data the wall is built from.</summary>
    private sealed class SelectedFace
    {
        public SelectedFace(
            XYZ normal,
            XYZ point,
            double areaSquareMeters,
            double sideDot,
            FaceExtents extents,
            XYZ? circleCenter,
            double radius)
        {
            Normal = normal;
            Point = point;
            AreaSquareMeters = areaSquareMeters;
            SideDot = sideDot;
            Edges = extents.Edges;
            MinZ = extents.MinZ;
            MaxZ = extents.MaxZ;
            CircleCenter = circleCenter;
            Radius = radius;
        }

        public XYZ Normal { get; }

        public XYZ Point { get; }

        public double AreaSquareMeters { get; }

        /// <summary>
        ///     How directly the face looks at the requested side, as a cosine (0..1): the direction
        ///     cosine between the face normal and the direction from the reference point for the
        ///     building-side modes, the requested local axis dot for the element-side modes.
        /// </summary>
        public double SideDot { get; }

        public IReadOnlyList<FaceEdge> Edges { get; }

        public double MinZ { get; }

        public double MaxZ { get; }

        /// <summary>The centre of the circle a cylindrical face lies on; <see langword="null" /> for a flat face.</summary>
        public XYZ? CircleCenter { get; }

        /// <summary>The radius of the circle a cylindrical face lies on; unused for a flat face.</summary>
        public double Radius { get; }

        /// <summary>Whether the face is a cylindrical one: its wall is built as a curved wall.</summary>
        public bool IsCurved => CircleCenter is not null;
    }

    /// <summary>
    ///     An edge of a face reduced to plain endpoints — and, for an arc, its circle — so it survives a
    ///     document regeneration.
    /// </summary>
    private sealed class FaceEdge
    {
        public FaceEdge(
            bool isLine,
            bool isArc,
            XYZ start,
            XYZ end,
            XYZ? arcCenter,
            XYZ? arcMiddle,
            double radius)
        {
            IsLine = isLine;
            IsArc = isArc;
            Start = start;
            End = end;
            ArcCenter = arcCenter;
            ArcMiddle = arcMiddle;
            Radius = radius;
        }

        /// <summary>Whether the edge is a straight line: a curved bottom edge cannot become a straight wall base.</summary>
        public bool IsLine { get; }

        /// <summary>Whether the edge is a circular arc: a straight bottom edge cannot become a curved wall base.</summary>
        public bool IsArc { get; }

        public XYZ Start { get; }

        public XYZ End { get; }

        /// <summary>The centre of the arc, <see langword="null" /> for a line.</summary>
        public XYZ? ArcCenter { get; }

        /// <summary>A point in the middle of the arc, <see langword="null" /> for a line.</summary>
        public XYZ? ArcMiddle { get; }

        /// <summary>The radius of the arc, zero for a line.</summary>
        public double Radius { get; }

        /// <summary>Tells whether both endpoints lie at the given Z level within the tolerance.</summary>
        public bool LiesAt(double z, double tolerance) =>
            Math.Abs(Start.Z - z) <= tolerance && Math.Abs(End.Z - z) <= tolerance;
    }

    /// <summary>The world Z range and edge endpoints of one face.</summary>
    private sealed class FaceExtents
    {
        public FaceExtents(double minZ, double maxZ, IReadOnlyList<FaceEdge> edges)
        {
            MinZ = minZ;
            MaxZ = maxZ;
            Edges = edges;
        }

        public double MinZ { get; }

        public double MaxZ { get; }

        public IReadOnlyList<FaceEdge> Edges { get; }
    }

    /// <summary>The selected faces of one element and the reason no face was selected.</summary>
    private sealed class FaceSelection
    {
        public FaceSelection(IReadOnlyList<SelectedFace> faces, string reason)
        {
            Faces = faces;
            Reason = reason;
        }

        public IReadOnlyList<SelectedFace> Faces { get; }

        public string Reason { get; }
    }

    /// <summary>Selected faces of one plane or of one cylinder: one future straight or curved wall.</summary>
    private sealed class FaceGroup
    {
        private readonly List<SelectedFace> _faces = new();

        public FaceGroup(SelectedFace face)
        {
            Normal = face.Normal;
            Point = face.Point;
            IsCurved = face.IsCurved;
            CircleCenter = face.CircleCenter;
            Radius = face.Radius;
        }

        public XYZ Normal { get; }

        public XYZ Point { get; }

        /// <summary>Whether the group faces are cylindrical: its wall is built as a curved wall.</summary>
        public bool IsCurved { get; }

        /// <summary>The centre of the circle of a curved group; <see langword="null" /> for a flat group.</summary>
        public XYZ? CircleCenter { get; }

        /// <summary>The radius of the circle of a curved group; unused for a flat group.</summary>
        public double Radius { get; }

        public IReadOnlyList<SelectedFace> Faces => _faces;

        public double AreaSquareMeters { get; private set; }

        public double MinZ { get; private set; } = double.MaxValue;

        public double MaxZ { get; private set; } = double.MinValue;

        /// <summary>The highest bottom level among the group faces: a non-zero spread means a stepped bottom.</summary>
        public double MaxFaceMinZ { get; private set; } = double.MinValue;

        /// <summary>
        ///     How directly the facade looks at the requested side: the largest absolute side dot among
        ///     its faces. The main facade of an element wins the choice of the wall with it.
        /// </summary>
        public double MaxSideDot { get; private set; }

        /// <summary>
        ///     Tells whether the face lies on the group surface: the group plane for flat faces, the same
        ///     axis centre and radius for cylindrical ones.
        /// </summary>
        public bool Matches(SelectedFace face)
        {
            if (face.IsCurved != IsCurved) return false;

            if (!IsCurved)
            {
                if (Normal.DotProduct(face.Normal) < NormalDotTolerance) return false;
                return Math.Abs(Normal.DotProduct(face.Point.Subtract(Point))) <= CoplanarTolerance;
            }

            var center = CircleCenter!;
            var other = face.CircleCenter!;
            return Math.Abs(center.X - other.X) <= CoplanarTolerance
                && Math.Abs(center.Y - other.Y) <= CoplanarTolerance
                && Math.Abs(Radius - face.Radius) <= CoplanarTolerance;
        }

        public void Add(SelectedFace face)
        {
            _faces.Add(face);
            AreaSquareMeters += face.AreaSquareMeters;
            MinZ = Math.Min(MinZ, face.MinZ);
            MaxZ = Math.Max(MaxZ, face.MaxZ);
            MaxFaceMinZ = Math.Max(MaxFaceMinZ, face.MinZ);
            MaxSideDot = Math.Max(MaxSideDot, Math.Abs(face.SideDot));
        }
    }
}
