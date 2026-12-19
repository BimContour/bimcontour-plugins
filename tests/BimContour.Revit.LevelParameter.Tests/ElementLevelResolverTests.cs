using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.LevelParameter.Core.Planning;
using BimContour.Revit.LevelParameter.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.LevelParameter.Tests;

/// <summary>
///     Revit API tests for <see cref="ElementLevelResolver" />: a room resolves to the level the model
///     associates it with even when its geometry spans several height bands, while other elements keep
///     the geometric rule regardless of their association.
/// </summary>
public sealed class ElementLevelResolverTests : RevitApiTest
{
    private readonly ElementLevelResolver _resolver = new(NullLogger<LevelParameterEngine>.Instance);

    private Document _document = null!;
    private Level _level2 = null!;
    private Level _level3 = null!;
    private Room _room = null!;
    private IReadOnlyList<LevelElevation> _bands = null!;
    private Dictionary<ElementId, string> _levelKeyById = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        using var transaction = new Transaction(_document, "Seed room levels");
        transaction.Start();

        var level1 = _document.CollectElements().OfClass<Level>().ToElements().Cast<Level>().First();
        _level2 = Level.Create(_document, level1.Elevation + 3.0.FromMeters());
        _level3 = Level.Create(_document, _level2.Elevation + 3.0.FromMeters());

        // Four 10 m tall walls around a 5 x 5 m spot on level 2: the room they bound reaches deep
        // into the band of level 3, so the geometric rule would place it on level 3.
        var wallTypeId = _document.GetDefaultElementTypeId(ElementTypeGroup.WallType);
        foreach (var curve in BoundaryCurves())
            Wall.Create(_document, curve, wallTypeId, _level2.Id, 10.0.FromMeters(), 0, false, false);

        _document.Regenerate();
        _room = _document.Create.NewRoom(_level2, new UV(2.5.FromMeters(), 2.5.FromMeters()));

        // Without an upper limit Revit caps the room at the level above, keeping its geometry in
        // level 2's band; the limit pushed into level 3's band makes the geometry disagree with
        // the association. The offset is set through the parameter: the LimitOffset property
        // setter rejects the value.
        _room.UpperLimit = _level3;
        _room.FindParameter(BuiltInParameter.ROOM_UPPER_OFFSET)!.Set(7.0.FromMeters());
        _document.Regenerate();

        var catalog = new LevelCatalogService();
        var levels = catalog.ListOrderedLevels(_document);
        _bands = catalog.ListLevelBands(_document);
        _levelKeyById = levels.ToDictionary(level => level.Id, level => level.UniqueId);

        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task Room_ResolvesByAssociation_WhenGeometryPointsElsewhere()
    {
        // The room's real geometry must fall into other bands — otherwise the test would not tell
        // the association apart from the geometric rule.
        var boundingBox = _room.get_BoundingBox(null)!;
        var geometricKey = LevelBand.KeyForSpan(boundingBox.Min.Z, boundingBox.Max.Z, _bands, ElementLevelResolver.LevelTolerance);
        await Assert.That(geometricKey).IsNotEqualTo(_level2.UniqueId);

        var key = _resolver.BandKeyOf(_room, _bands, _levelKeyById);

        await Assert.That(key).IsEqualTo(_level2.UniqueId);
        await Assert.That(_room.LevelId.ToLong()).IsEqualTo(_level2.Id.ToLong());
    }

    [Test]
    public async Task Wall_StillResolvesByGeometry()
    {
        // The seeded walls are associated with level 2, but their geometry spans into the band of
        // level 3 — the association must not decide for non-spatial elements.
        var wall = _document.CollectElements().OfClass<Wall>().ToElements().First();
        var boundingBox = wall.get_BoundingBox(null)!;
        var geometricKey = LevelBand.KeyForSpan(boundingBox.Min.Z, boundingBox.Max.Z, _bands, ElementLevelResolver.LevelTolerance);
        await Assert.That(geometricKey).IsNotEqualTo(_level2.UniqueId);
        await Assert.That(wall.LevelId.ToLong()).IsEqualTo(_level2.Id.ToLong());

        var key = _resolver.BandKeyOf(wall, _bands, _levelKeyById);

        await Assert.That(key).IsEqualTo(geometricKey);
    }

    [Test]
    public async Task Bands_FollowModelCoordinates_WhenProjectBasePointIsMoved()
    {
        // A file may have its project base point sitting on a floor datum (the model's zero): then
        // Level.Elevation is a project coordinate and no longer matches the model coordinates the
        // bounding boxes are read in. The bands come from Level.ProjectElevation, otherwise the whole
        // model is compared against datums shifted by the base point's elevation and every element
        // receives the level above its own.
        var shortWall = CreateShortWallOnLevel2();
        var levels = _document.CollectElements().OfClass<Level>().ToElements().Cast<Level>()
            .OrderBy(level => level.Elevation)
            .ToList();
        var levelKeyById = levels.ToDictionary(level => level.Id, level => level.UniqueId);

        MoveProjectBasePointUp(5.55.FromMeters());

        var boundingBox = shortWall.get_BoundingBox(null)!;

        // Project-coordinate bands lose the wall's own level — the defect the model-coordinate
        // bands fix.
        var projectBands = levels
            .Select(level => new LevelElevation(level.UniqueId, level.Elevation))
            .ToList();
        var projectKey = LevelBand.KeyForSpan(boundingBox.Min.Z, boundingBox.Max.Z, projectBands, ElementLevelResolver.LevelTolerance);
        await Assert.That(projectKey).IsNotEqualTo(_level2.UniqueId);

        // Model-coordinate bands keep the wall on the level its geometry sits on.
        var modelBands = new LevelCatalogService().ListLevelBands(_document);
        var geometricKey = LevelBand.KeyForSpan(boundingBox.Min.Z, boundingBox.Max.Z, modelBands, ElementLevelResolver.LevelTolerance);
        await Assert.That(geometricKey).IsEqualTo(_level2.UniqueId);
        await Assert.That(_resolver.BandKeyOf(shortWall, modelBands, levelKeyById)).IsEqualTo(_level2.UniqueId);
    }

    /// <summary>
    ///     A wall whose 2.5 m height stays inside level 2's band (level spacing is 3 m), unlike the
    ///     room-bounding walls <see cref="SeedModel" /> creates.
    /// </summary>
    private Wall CreateShortWallOnLevel2()
    {
        using var transaction = new Transaction(_document, "Seed short wall");
        transaction.Start();

        var wallTypeId = _document.GetDefaultElementTypeId(ElementTypeGroup.WallType);
        var z = _level2.Elevation;
        var wall = Wall.Create(
            _document,
            Line.CreateBound(new XYZ(10.0.FromMeters(), 0, z), new XYZ(15.0.FromMeters(), 0, z)),
            wallTypeId,
            _level2.Id,
            2.5.FromMeters(),
            0,
            false,
            false);

        _document.Regenerate();
        transaction.Commit();
        return wall;
    }

    /// <summary>
    ///     Moves the project base point up, the way a project sets its zero on a floor datum: the
    ///     element geometry keeps its model coordinates while every <see cref="Level.Elevation" />
    ///     drops by the offset.
    /// </summary>
    private void MoveProjectBasePointUp(double offset)
    {
        using var transaction = new Transaction(_document, "Move project base point");
        transaction.Start();

        var basePoint = BasePoint.GetProjectBasePoint(_document);
        basePoint.Pinned = false;
        ElementTransformUtils.MoveElement(_document, basePoint.Id, new XYZ(0, 0, offset));

        _document.Regenerate();
        transaction.Commit();
    }

    private IEnumerable<Curve> BoundaryCurves()
    {
        var z = _level2.Elevation;
        var a = new XYZ(0, 0, z);
        var b = new XYZ(5.0.FromMeters(), 0, z);
        var c = new XYZ(5.0.FromMeters(), 5.0.FromMeters(), z);
        var d = new XYZ(0, 5.0.FromMeters(), z);
        yield return Line.CreateBound(a, b);
        yield return Line.CreateBound(b, c);
        yield return Line.CreateBound(c, d);
        yield return Line.CreateBound(d, a);
    }
}
