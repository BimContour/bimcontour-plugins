using System.Globalization;
using BimContour.Revit.PanelToWall.Localization;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.PanelToWall.Services;

/// <summary>
///     Validates one curtain wall and builds the plan for the "bottom row → walls" replacement. The
///     planner never modifies the document: the same plan is used for the preview table and again
///     inside the per-curtain-wall transaction.
/// </summary>
/// <remarks>
///     <para>
///         A match requires a specific, conservative pattern (the one the model uses):
///         the bottom row consists only of target-type system panels; there are no windows/doors or
///         wall-panels in that row; above the bottom row each column has exactly one hosted wall-panel
///         starting at the bottom U grid line; there are no windows/doors in the cell above it. The
///         bottom U grid line sits slightly above the panel top (10 mm in this model).
///     </para>
///     <para>
///         The replacement keeps the upper grid in place: the wall base is raised by the panel height,
///         the U grid lines are moved back, the bottom U line (which would end up on the wall base and
///         is rejected by Revit at commit) is removed, and the glazing wall-panels Revit deletes with
///         that line are recreated on the merged cells via <see cref="CurtainGrid.ChangePanelType" />.
///     </para>
/// </remarks>
internal sealed class PanelToWallPlanner
{
    private const double MmPerFoot = 304.8;
    private const double ToleranceMm = 0.5;

    private readonly Dictionary<string, WallType?> _wallTypes = new(StringComparer.OrdinalIgnoreCase);
    private string? _wallTypesDocumentKey;
    private bool _wallTypesLoaded;

    private static double Mm(double feet) => feet * MmPerFoot;

    private static double Feet(double millimetres) => millimetres / MmPerFoot;

    private static double Z(CurtainGridLine line)
    {
        var curve = line.FullCurve;
        return (curve.GetEndPoint(0).Z + curve.GetEndPoint(1).Z) / 2.0;
    }

    private static string TypeName(Document document, Element element)
    {
        try
        {
            var type = document.GetElement(element.GetTypeId());
            return type?.Name?.Trim() ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static double Along(XYZ point, XYZ origin, XYZ direction)
        => (point.X - origin.X) * direction.X + (point.Y - origin.Y) * direction.Y;

    private static double Perp(XYZ point, XYZ origin, XYZ normal)
        => (point.X - origin.X) * normal.X + (point.Y - origin.Y) * normal.Y;

    private static bool IsWallPanel(Element element)
        => element is Wall
           && element.Category is not null
           && element.Category.Id.ToLong() == (long)BuiltInCategory.OST_CurtainWallPanels;

    public PanelToWallPlan? TryCreate(
        Document document,
        Wall? host,
        IReadOnlyList<long> selectedPanelIds,
        bool selectedByWall,
        AppSettings settings,
        out string issue,
        IReadOnlyList<Panel>? knownBottomPanels = null)
    {
        issue = string.Empty;
        var fallbackBaseTypeNames = PanelToWallConstants.ParseBaseWallTypeFallbackNames(settings.BaseWallTypeFallbackNames);
        var maxPanelGapMm = Math.Max(0, settings.MaxPanelGapMm);
        var aboveStartToleranceMm = Math.Max(0, settings.AboveStartToleranceMm);

        if (host is null || host.CurtainGrid is null) return Fail(PanelToWallText.NotCurtainWallText, out issue);

        // Curtain walls are often members of Revit groups. Editing a group member outside group edit
        // mode is forbidden by Revit (and can raise a dialog). With UngroupGroups the group instances
        // are ungrouped inside the row transaction before any edit; otherwise grouped rows are
        // skipped before any transaction is started.
        if (!settings.UngroupGroups)
        {
            var hostGroupName = GetGroupName(document, host);
            if (hostGroupName is not null) return Fail(PanelToWallText.HostInGroupText(hostGroupName), out issue);
        }

        var grid = host.CurtainGrid;
        if (document.GetElement(host.LevelId) is not Level level) return Fail(PanelToWallText.NoLevelOrGridText, out issue);
        if (host.Location is not LocationCurve location || location.Curve is not Line axis) return Fail(PanelToWallText.NotStraightText, out issue);

        var direction = new XYZ(axis.GetEndPoint(1).X - axis.GetEndPoint(0).X, axis.GetEndPoint(1).Y - axis.GetEndPoint(0).Y, 0);
        if (direction.GetLength() < Feet(1)) return Fail(PanelToWallText.NotStraightText, out issue);
        direction = direction.Normalize();
        var origin = new XYZ(axis.GetEndPoint(0).X, axis.GetEndPoint(0).Y, 0);

        XYZ normal;
        try
        {
            var orientation = host.Orientation;
            normal = new XYZ(orientation.X, orientation.Y, 0);
            if (normal.GetLength() < Feet(1)) return Fail(PanelToWallText.NoExteriorSideText, out issue);
            normal = normal.Normalize();
        }
        catch (Exception)
        {
            return Fail(PanelToWallText.NoExteriorSideText, out issue);
        }

        var uLines = new List<CurtainGridLine>();
        foreach (var gridLineId in grid.GetUGridLineIds())
        {
            if (document.GetElement(gridLineId) is CurtainGridLine gridLine) uLines.Add(gridLine);
        }

        uLines.Sort((left, right) => Z(left).CompareTo(Z(right)));
        if (uLines.Count < 2) return Fail(PanelToWallText.TooFewGridLinesText, out issue);
        var u0 = Z(uLines[0]);

        var targetTypeName = string.IsNullOrWhiteSpace(settings.TargetPanelTypeName)
            ? PanelToWallConstants.DefaultTargetPanelTypeName
            : settings.TargetPanelTypeName.Trim();

        var bottomPanels = new List<Panel>();
        if (knownBottomPanels is not null)
        {
            bottomPanels.AddRange(knownBottomPanels);
        }
        else
        {
            foreach (var panelId in grid.GetPanelIds())
            {
                if (document.GetElement(panelId) is not Panel panel) continue;

                var u = ElementId.InvalidElementId;
                var v = ElementId.InvalidElementId;
                panel.GetRefGridLines(ref u, ref v);
                if (u == ElementId.InvalidElementId) bottomPanels.Add(panel);
            }
        }

        if (bottomPanels.Count == 0) return Fail(PanelToWallText.NoBottomPanelsText, out issue);

        if (!selectedByWall)
        {
            if (selectedPanelIds.Count == 0) return Fail(PanelToWallText.NoBottomPanelsText, out issue);
            var bottomIds = new HashSet<long>(bottomPanels.Select(panel => panel.Id.ToLong()));
            foreach (var selectedId in selectedPanelIds)
            {
                var selected = selectedId > 0 ? document.GetElement(selectedId.ToElementId()) as Panel : null;
                if (selected is null || !bottomIds.Contains(selectedId))
                    return Fail(PanelToWallText.SelectedPanelNotBottomText, out issue);

                var selectedTypeName = TypeName(document, selected);
                if (!string.Equals(selectedTypeName, targetTypeName, StringComparison.OrdinalIgnoreCase))
                    return Fail(PanelToWallText.SelectedPanelNotTargetText(selectedTypeName, targetTypeName), out issue);
            }
        }

        var otherTypes = bottomPanels
            .Select(panel => TypeName(document, panel))
            .Where(typeName => !string.Equals(typeName, targetTypeName, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (otherTypes.Count > 0)
            return Fail(PanelToWallText.MixedBottomTypesText(string.Join(", ", otherTypes)), out issue);

        var boxes = new List<BoundingBoxXYZ>(bottomPanels.Count);
        foreach (var panel in bottomPanels)
        {
            var box = panel.get_BoundingBox(null);
            if (box is null) return Fail(PanelToWallText.PanelGeometryMissingText(panel.Id.ToLong()), out issue);
            boxes.Add(box);
        }

        var rowBase = boxes.Min(box => box.Min.Z);
        var rowTop = boxes.Max(box => box.Max.Z);
        if (boxes.Any(box => Mm(Math.Abs(box.Min.Z - rowBase)) > ToleranceMm || Mm(Math.Abs(box.Max.Z - rowTop)) > ToleranceMm))
            return Fail(PanelToWallText.PanelElevationsDifferText, out issue);
        if (Mm(rowTop - rowBase) < 1) return Fail(PanelToWallText.PanelElevationsDifferText, out issue);

        var hostBox = host.get_BoundingBox(null);
        if (hostBox is null) return Fail(PanelToWallText.NoLevelOrGridText, out issue);
        if (Mm(Math.Abs(hostBox.Min.Z - rowBase)) > 1.0) return Fail(PanelToWallText.BaseMismatchText, out issue);
        if (Mm(hostBox.Max.Z - rowTop) < 1) return Fail(PanelToWallText.HostTopTooLowText, out issue);

        var gap = u0 - rowTop;
        if (Mm(gap) < -ToleranceMm || Mm(gap) > maxPanelGapMm)
            return Fail(PanelToWallText.PanelGapOutOfRangeText(Math.Round(Mm(gap), 1)), out issue);
        if (Mm(gap) < 0) gap = 0;

        var targetPanel = bottomPanels[0];
        var panelType = document.GetElement(targetPanel.GetTypeId()) as ElementType;
        if (panelType is null) return Fail(PanelToWallText.PanelTypeThicknessMissingText(targetTypeName), out issue);

        var thicknessParameter = panelType.LookupParameter("Толщина");
        if (thicknessParameter is null || thicknessParameter.StorageType != StorageType.Double)
            return Fail(PanelToWallText.PanelTypeThicknessMissingText(targetTypeName), out issue);
        var thickness = thicknessParameter.AsDouble();
        if (Mm(thickness) < 1) return Fail(PanelToWallText.PanelTypeThicknessMissingText(targetTypeName), out issue);

        var materialParameter = panelType.LookupParameter("Материал");
        var materialId = materialParameter is not null && materialParameter.StorageType == StorageType.ElementId
            ? materialParameter.AsElementId()
            : ElementId.InvalidElementId;
        if (materialId is null || materialId == ElementId.InvalidElementId)
            return Fail(PanelToWallText.PanelTypeMaterialMissingText(targetTypeName), out issue);

        var baseTypeName = string.IsNullOrWhiteSpace(settings.BaseWallTypeName)
            ? PanelToWallConstants.DefaultBaseWallTypeName
            : settings.BaseWallTypeName.Trim();
        var baseType = FindWallType(document, baseTypeName);
        if (baseType is null)
        {
            foreach (var fallbackName in fallbackBaseTypeNames)
            {
                baseType = FindWallType(document, fallbackName);
                if (baseType is not null) break;
            }
        }

        if (baseType is null)
            return Fail(PanelToWallText.BaseTypeMissingText(
                baseTypeName,
                string.Join(", ", fallbackBaseTypeNames)), out issue);

        var baseStructure = baseType.GetCompoundStructure();
        if (baseStructure is null || baseStructure.LayerCount != 1)
            return Fail(PanelToWallText.BaseTypeLayersText(baseType.Name), out issue);

        var thicknessMm = Math.Round(Mm(thickness), 3);
        var typeNamePrefix = string.IsNullOrWhiteSpace(settings.NewWallTypeNamePrefix)
            ? baseType.Name
            : settings.NewWallTypeNamePrefix.Trim();
        var newTypeName = typeNamePrefix + "_" + thicknessMm.ToString("0.###", CultureInfo.InvariantCulture);
        var existingType = new FilteredElementCollector(document)
            .OfClass(typeof(WallType))
            .Cast<WallType>()
            .FirstOrDefault(type => string.Equals(type.Name?.Trim(), newTypeName, StringComparison.OrdinalIgnoreCase));
        ElementId? existingTypeId = null;
        if (existingType is not null)
        {
            var structure = existingType.GetCompoundStructure();
            var materialMatches = structure is not null
                                  && structure.LayerCount == 1
                                  && structure.GetMaterialId(0) == materialId;
            if (!materialMatches || Mm(Math.Abs(structure!.GetWidth() - thickness)) > ToleranceMm)
                return Fail(PanelToWallText.ExistingTypeMismatchText(newTypeName), out issue);
            existingTypeId = existingType.Id;
        }

        var typeSpec = new PanelToWallTypeSpec
        {
            TypeName = newTypeName,
            BaseTypeName = baseType.Name,
            BaseTypeFallbackNames = string.Join(", ", fallbackBaseTypeNames),
            BaseTypeId = baseType.Id,
            Thickness = thickness,
            MaterialId = materialId,
            Code = panelType.LookupParameter("Код по классификатору")?.AsString() ?? string.Empty,
            Description = panelType.LookupParameter("Описание")?.AsString() ?? string.Empty,
            ExistingTypeId = existingTypeId
        };

        var columns = new List<PanelToWallColumnPlan>(bottomPanels.Count);
        double? referencePerp = null;
        for (var index = 0; index < bottomPanels.Count; index++)
        {
            var panel = bottomPanels[index];
            var box = boxes[index];
            var widthParameter = panel.LookupParameter("Ширина");
            if (widthParameter is null || widthParameter.StorageType != StorageType.Double)
                return Fail(PanelToWallText.PanelWidthMissingText(panel.Id.ToLong()), out issue);
            var width = widthParameter.AsDouble();
            if (Mm(width) < 1) return Fail(PanelToWallText.PanelWidthMissingText(panel.Id.ToLong()), out issue);

            var center = new XYZ((box.Min.X + box.Max.X) / 2.0, (box.Min.Y + box.Max.Y) / 2.0, 0);
            var alongCenter = Along(center, origin, direction);
            var perpCenter = Perp(center, origin, normal);
            if (referencePerp is null) referencePerp = perpCenter;
            else if (Mm(Math.Abs(perpCenter - referencePerp.Value)) > 1.0)
                return Fail(PanelToWallText.PanelOffsetsDifferText, out issue);

            columns.Add(new PanelToWallColumnPlan
            {
                Panel = panel,
                PanelId = panel.Id.ToLong(),
                Width = width,
                BaseZ = box.Min.Z,
                TopZ = box.Max.Z,
                Center = center,
                AlongMin = alongCenter - width / 2.0,
                AlongMax = alongCenter + width / 2.0,
                AboveWall = null!,
                AboveWallType = null!,
                AboveTopZ = 0,
                AboveWallParameters = new Dictionary<string, ParamSnapshot>(StringComparer.Ordinal),
                PanelParameters = PanelToWallParameters.Capture(panel, PanelToWallParameters.RemovedPanel)
            });
        }

        // Hosted elements of the curtain wall: wall-panels (class Wall, category "Curtain wall
        // panels") and family instances (windows/doors and family panels; mullions are excluded).
        var hostedWallPanels = new List<Wall>();
        var hostedFamilyInstances = new List<Element>();
        var bottomPanelIds = new HashSet<long>(bottomPanels.Select(panel => panel.Id.ToLong()));
        foreach (var dependentId in host.GetDependentElements(null))
        {
            var dependent = document.GetElement(dependentId);
            if (dependent is null || dependent.Id == host.Id) continue;

            if (IsWallPanel(dependent)) hostedWallPanels.Add((Wall)dependent);
            else if (dependent is FamilyInstance && dependent is not Mullion) hostedFamilyInstances.Add(dependent);
        }

        // All elements the operation may modify must be outside groups, not only the host.
        if (!settings.UngroupGroups)
        {
            foreach (var element in bottomPanels.Cast<Element>().Concat(hostedWallPanels).Concat(hostedFamilyInstances))
            {
                var groupName = GetGroupName(document, element);
                if (groupName is not null)
                    return Fail(PanelToWallText.ElementInGroupText(element.Id.ToLong(), groupName), out issue);
            }
        }

        foreach (var wallPanel in hostedWallPanels)
        {
            var box = wallPanel.get_BoundingBox(null);
            if (box is null) continue;
            if (box.Min.Z < rowTop - Feet(ToleranceMm) && box.Max.Z > rowBase + Feet(ToleranceMm))
                return Fail(PanelToWallText.WallPanelInBottomText, out issue);
        }

        foreach (var familyInstance in hostedFamilyInstances)
        {
            if (familyInstance is Panel && bottomPanelIds.Contains(familyInstance.Id.ToLong())) continue;
            var box = familyInstance.get_BoundingBox(null);
            if (box is null) continue;
            if (box.Min.Z < rowTop - Feet(ToleranceMm) && box.Max.Z > rowBase + Feet(ToleranceMm))
                return Fail(PanelToWallText.WindowInBottomText, out issue);
        }

        var aboveCandidates = new List<Wall>();
        foreach (var wallPanel in hostedWallPanels)
        {
            var box = wallPanel.get_BoundingBox(null);
            if (box is null) continue;
            if (box.Min.Z >= u0 - Feet(ToleranceMm) && box.Min.Z <= u0 + gap + Feet(aboveStartToleranceMm) && box.Max.Z > rowTop + Feet(ToleranceMm))
                aboveCandidates.Add(wallPanel);
        }

        if (aboveCandidates.Count != bottomPanels.Count)
            return Fail(PanelToWallText.AboveWallCountMismatchText(aboveCandidates.Count, bottomPanels.Count), out issue);

        var candidateRanges = new Dictionary<long, (double Min, double Max)>();
        foreach (var wallPanel in aboveCandidates)
        {
            if (wallPanel.Location is not LocationCurve wallLocation || wallLocation.Curve is not Line wallAxis)
                return Fail(PanelToWallText.AboveWallNotStraightText(wallPanel.Id.ToLong()), out issue);

            var wallDirection = wallAxis.GetEndPoint(1) - wallAxis.GetEndPoint(0);
            wallDirection = new XYZ(wallDirection.X, wallDirection.Y, 0);
            if (wallDirection.GetLength() < Feet(1)) return Fail(PanelToWallText.AboveWallNotStraightText(wallPanel.Id.ToLong()), out issue);
            wallDirection = wallDirection.Normalize();

            // The wall-panel must run along the curtain wall axis; a skewed hosted wall is not a
            // bottom-row cell infill and must not be recreated by this operation.
            if (Math.Abs(wallDirection.X * direction.X + wallDirection.Y * direction.Y) < 0.99)
                return Fail(PanelToWallText.AboveWallMismatchText, out issue);

            var start = Along(wallAxis.GetEndPoint(0), origin, direction);
            var end = Along(wallAxis.GetEndPoint(1), origin, direction);
            candidateRanges[wallPanel.Id.ToLong()] = (Math.Min(start, end), Math.Max(start, end));
        }

        var matches = new Dictionary<long, long>();
        foreach (var column in columns)
        {
            var matching = new List<long>();
            foreach (var wallPanel in aboveCandidates)
            {
                var range = candidateRanges[wallPanel.Id.ToLong()];
                var overlap = Math.Min(column.AlongMax, range.Max) - Math.Max(column.AlongMin, range.Min);
                var width = range.Max - range.Min;
                if (overlap > 0.5 * Math.Min(column.Width, width)) matching.Add(wallPanel.Id.ToLong());
            }

            if (matching.Count != 1) return Fail(PanelToWallText.AboveWallMismatchText, out issue);
            if (matches.ContainsValue(matching[0])) return Fail(PanelToWallText.AboveWallMismatchText, out issue);
            matches[column.PanelId] = matching[0];
        }

        if (matches.Count != aboveCandidates.Count) return Fail(PanelToWallText.AboveWallMismatchText, out issue);

        var aboveById = aboveCandidates.ToDictionary(wallPanel => wallPanel.Id.ToLong());
        for (var index = 0; index < columns.Count; index++)
        {
            var column = columns[index];
            var aboveWall = aboveById[matches[column.PanelId]];
            if (document.GetElement(aboveWall.GetTypeId()) is not WallType aboveWallType)
                return Fail(PanelToWallText.AboveWallMismatchText, out issue);

            var aboveBox = aboveWall.get_BoundingBox(null);
            if (aboveBox is null) return Fail(PanelToWallText.AboveWallMismatchText, out issue);

            var aboveTop = aboveBox.Max.Z;
            var cellTop = aboveTop + gap;

            // No window/door may sit in the cell that is merged with the removed bottom row.
            foreach (var familyInstance in hostedFamilyInstances)
            {
                if (familyInstance is Panel && bottomPanelIds.Contains(familyInstance.Id.ToLong())) continue;
                var box = familyInstance.get_BoundingBox(null);
                if (box is null) continue;
                if (box.Min.Z >= cellTop - Feet(ToleranceMm) || box.Max.Z <= u0 + Feet(ToleranceMm)) continue;

                var center = new XYZ((box.Min.X + box.Max.X) / 2.0, (box.Min.Y + box.Max.Y) / 2.0, 0);
                var along = Along(center, origin, direction);
                if (along >= column.AlongMin - Feet(5) && along <= column.AlongMax + Feet(5))
                    return Fail(PanelToWallText.WindowInMergedCellText, out issue);
            }

            // No other wall-panel may overlap the cell above (the matched one is expected).
            foreach (var wallPanel in hostedWallPanels)
            {
                if (wallPanel.Id == aboveWall.Id) continue;
                var box = wallPanel.get_BoundingBox(null);
                if (box is null) continue;
                if (box.Max.Z <= u0 + Feet(ToleranceMm) || box.Min.Z >= aboveTop - Feet(ToleranceMm)) continue;
                if (wallPanel.Location is not LocationCurve wallLocation || wallLocation.Curve is not Line wallAxis) continue;

                var start = Along(wallAxis.GetEndPoint(0), origin, direction);
                var end = Along(wallAxis.GetEndPoint(1), origin, direction);
                var overlap = Math.Min(column.AlongMax, Math.Max(start, end)) - Math.Max(column.AlongMin, Math.Min(start, end));
                if (overlap > Feet(1) && Mm(overlap) > 1)
                    return Fail(PanelToWallText.WallPanelInMergedCellText, out issue);
            }

            columns[index] = new PanelToWallColumnPlan
            {
                Panel = column.Panel,
                PanelId = column.PanelId,
                Width = column.Width,
                BaseZ = column.BaseZ,
                TopZ = column.TopZ,
                Center = column.Center,
                AlongMin = column.AlongMin,
                AlongMax = column.AlongMax,
                AboveWall = aboveWall,
                AboveWallType = aboveWallType,
                AboveTopZ = aboveTop,
                AboveWallParameters = PanelToWallParameters.Capture(aboveWall, PanelToWallParameters.AboveWallPanel),
                PanelParameters = column.PanelParameters
            };
        }

        return new PanelToWallPlan
        {
            Host = host,
            Level = level,
            RowBaseZ = rowBase,
            RowTopZ = rowTop,
            Delta = rowTop - rowBase,
            Gap = gap,
            HostTopZ = hostBox.Max.Z,
            // Wall.Create measures the base offset from the level's project elevation (which differs
            // from Level.Elevation when the project base point is displaced, e.g. in A).
            LevelElevation = level.ProjectElevation,
            AxisOrigin = origin,
            AxisDirection = direction,
            ExteriorNormal = normal,
            ULineIds = uLines.Select(line => line.Id).ToList(),
            ULineZ = uLines.Select(Z).ToList(),
            Columns = columns,
            WallType = typeSpec,
            TargetPanelTypeName = targetTypeName,
            HostWorksetId = host.WorksetId ?? WorksetId.InvalidWorksetId
        };
    }

    /// <summary>
    ///     Starts a new planning scope: the type cache is rebuilt on the next lookup. The service
    ///     calls this once per selection read and once per run, so no Revit element wrapper is kept
    ///     between Revit API contexts.
    /// </summary>
    public void BeginScope()
    {
        _wallTypes.Clear();
        _wallTypesDocumentKey = null;
        _wallTypesLoaded = false;
    }

    /// <summary>
    ///     Adds a wall type created by the current run to the cache so the next curtain wall reuses it
    ///     instead of creating a duplicate type.
    /// </summary>
    public void RegisterWallType(WallType wallType)
    {
        var name = wallType?.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return;

        _wallTypes[name!] = wallType;
    }

    /// <summary>
    ///     Drops a wall type from the cache, e.g. after a failed sub-transaction rolled the type's
    ///     creation back; the next curtain wall resolves it from the document again.
    /// </summary>
    public void ForgetWallType(string typeName)
    {
        _wallTypes.Remove(typeName);
    }

    private void EnsureWallTypes(Document document)
    {
        var documentKey = DocumentIdentity.Key(document) ?? string.Empty;
        if (_wallTypesLoaded && string.Equals(_wallTypesDocumentKey, documentKey, StringComparison.Ordinal)) return;

        _wallTypes.Clear();
        _wallTypesDocumentKey = documentKey;
        _wallTypesLoaded = true;
        foreach (var wallType in new FilteredElementCollector(document).OfClass(typeof(WallType)).Cast<WallType>())
        {
            var name = wallType.Name?.Trim();
            if (!string.IsNullOrEmpty(name)) _wallTypes[name!] = wallType;
        }
    }

    /// <summary>
    ///     Returns the group name when the element is a group member, or null for an ungrouped element.
    /// </summary>
    private static string? GetGroupName(Document document, Element element)
    {
        try
        {
            var groupId = element.GroupId;
            if (groupId is null || groupId == ElementId.InvalidElementId) return null;

            return (document.GetElement(groupId) as Group)?.Name?.Trim() ?? PanelToWallText.UnnamedGroupText;
        }
        catch (Exception)
        {
            return PanelToWallText.UnnamedGroupText;
        }
    }

    private WallType? FindWallType(Document document, string name)
    {
        EnsureWallTypes(document);
        if (_wallTypes.TryGetValue(name, out var cached)) return cached;

        var found = new FilteredElementCollector(document)
            .OfClass(typeof(WallType))
            .Cast<WallType>()
            .FirstOrDefault(type => string.Equals(type.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase));
        _wallTypes[name] = found;
        return found;
    }

    private static PanelToWallPlan? Fail(string message, out string issue)
    {
        issue = message;
        return null;
    }
}
