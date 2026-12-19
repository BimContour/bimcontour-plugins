using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Core.ElementFilter;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Revit API tests for <see cref="ElementFilterResolver" />: category narrowing, native text and
///     numeric rules, client-side pseudo parameters, exclusions and the AND/OR combination, plus the
///     warning a rule about a missing parameter must produce.
/// </summary>
/// <remarks>
///     The active-view scope is not covered: a document created via <c>NewProjectDocument</c> has no
///     active view (the test session has no UI document), so the resolver's documented fallback to the
///     whole project would be the only thing such a test could observe.
/// </remarks>
public sealed class FilterResolverTests : RevitApiTest
{
    private Document _document = null!;
    private Wall _wall = null!;
    private Floor _floor = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        using var transaction = new Transaction(_document, "Seed model");
        transaction.Start();
        var level = _document.CollectElements().OfClass<Level>().FirstOrDefault() as Level
                    ?? Level.Create(_document, 0);

        _wall = Wall.Create(_document, Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0)), level.Id, false);
        _wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Set("Alpha");
        _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!.Set(2000d.FromMillimeters());
        _wall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!.Set("Тип стены");

        var profile = new CurveLoop();
        profile.Append(Line.CreateBound(new XYZ(10, 0, 0), new XYZ(15, 0, 0)));
        profile.Append(Line.CreateBound(new XYZ(15, 0, 0), new XYZ(15, 5, 0)));
        profile.Append(Line.CreateBound(new XYZ(15, 5, 0), new XYZ(10, 5, 0)));
        profile.Append(Line.CreateBound(new XYZ(10, 5, 0), new XYZ(10, 0, 0)));
        var floorType = Floor.GetDefaultFloorType(_document, false);
        _floor = Floor.Create(_document, new List<CurveLoop> { profile }, floorType, level.Id);
        _floor.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Set("Beta");
        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task CategoryFilter_Walls_ReturnsOnlyWalls()
    {
        var resolution = Resolve(Categories("OST_Walls"));

        await Assert.That(resolution.Warning).IsNull();
        await Assert.That(resolution.Elements.Count).IsEqualTo(1);
        await Assert.That(resolution.Elements[0].Id.ToLong()).IsEqualTo(_wall.Id.ToLong());
    }

    [Test]
    public async Task CategoryFilter_Floors_ReturnsOnlyFloors()
    {
        var resolution = Resolve(Categories("OST_Floors"));

        await Assert.That(resolution.Elements.Count).IsEqualTo(1);
        await Assert.That(resolution.Elements[0].Id.ToLong()).IsEqualTo(_floor.Id.ToLong());
    }

    [Test]
    public async Task EmptyFilter_ReturnsEveryModelInstance()
    {
        var resolution = Resolve(new ElementFilterDefinition(
            Array.Empty<string>(),
            Array.Empty<ParameterEqualityRule>()));

        var ids = resolution.Elements.Select(element => element.Id.ToLong()).ToList();
        await Assert.That(ids.Contains(_wall.Id.ToLong())).IsTrue();
        await Assert.That(ids.Contains(_floor.Id.ToLong())).IsTrue();
        await Assert.That(resolution.Elements.All(element => element.Category.CategoryType == CategoryType.Model)).IsTrue();
    }

    [Test]
    public async Task UnknownCategoryKey_ReturnsEmptyWithoutWarning()
    {
        var resolution = Resolve(Categories("OST_ThisCategoryDoesNotExist"));

        await Assert.That(resolution.Warning).IsNull();
        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task TextRuleEquals_MatchesOnlyTheWall()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Equals, "Alpha"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task TextRuleContains_MatchesOnlyTheWall()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Contains, "lph"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task TextRuleNotEquals_MatchesOnlyTheFloor()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.NotEquals, "Alpha"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _floor.Id.ToLong() });
    }

    [Test]
    public async Task TextRuleNotContains_MatchesOnlyTheFloor()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.NotContains, "Alph"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _floor.Id.ToLong() });
    }

    /// <summary>
    ///     A rule may name a type parameter; the native filter must resolve it through the element's
    ///     type, exactly as the parameter catalog and the assignment target do.
    /// </summary>
    [Test]
    public async Task TypeParameterRule_MatchesTheWallByTypeValue()
    {
        var parameterName = _wall.WallType
            .FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!.Definition.Name;

        var resolution = Resolve(WithRule(ParameterRuleOperator.Equals, "Тип стены", parameterName));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task DoubleRuleLessThanLimit_MatchesWallOffsetInMillimeters()
    {
        // The seeded offset is 2000 mm; «3000» must be read as 3000 millimetres, not as feet/meters.
        var resolution = Resolve(WithRule(ParameterRuleOperator.Less, "3000", BaseOffsetName()));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task DoubleRuleGreaterThanLimit_DoesNotMatchWallOffsetInMillimeters()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Greater, "3000", BaseOffsetName()));

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task DoubleRuleEqualsWithinTolerance_MatchesNearValue()
    {
        var resolution = Resolve(WithRule(
            ParameterRuleOperator.Equals,
            "1999.5",
            BaseOffsetName(),
            tolerance: 0.01));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task DoubleRuleEqualsOutsideDefaultTolerance_DoesNotMatchNearValue()
    {
        var resolution = Resolve(WithRule(
            ParameterRuleOperator.Equals,
            "1999.5",
            BaseOffsetName(),
            ParameterEqualityRule.DefaultTolerance));

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task DoubleRuleWithUnitSuffix_MatchesWallOffsetInMillimeters()
    {
        using (var transaction = new Transaction(_document, "Set wall offset"))
        {
            transaction.Start();
            _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!.Set(2100d.FromMillimeters());
            transaction.Commit();
        }

        // «2.1 m» must be read as metres through the document's units, not as bare 2.1 millimetres.
        var resolution = Resolve(WithRule(ParameterRuleOperator.Equals, "2.1 m", BaseOffsetName()));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task DoubleRuleWithUnknownUnit_ReturnsEmptyWithWarning()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Equals, "2100 попугаев", BaseOffsetName()));

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
        await Assert.That(resolution.Warning).IsNotNull();
        await Assert.That(resolution.Warning!.Contains("единица")).IsTrue();
        await Assert.That(resolution.Warning!.Contains("попугаев")).IsTrue();
    }

    [Test]
    public async Task DoubleRuleContains_ComparesTheDisplayedText()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Contains, "200", BaseOffsetName()));

        await Assert.That(Ids(resolution).Contains(_wall.Id.ToLong())).IsTrue();
    }

    [Test]
    public async Task DoubleRuleNotContains_DoesNotMatchTheValue()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.NotContains, "200", BaseOffsetName()));

        await Assert.That(Ids(resolution).Contains(_wall.Id.ToLong())).IsFalse();
    }

    [Test]
    public async Task MissingParameter_NotEquals_MatchesAlikeInAndAndOr()
    {
        var rule = new ParameterEqualityRule(RoomBoundingName(), "not-a-number", ParameterRuleOperator.NotEquals);
        // No category restriction: both variants see the same base set, so only the rule logic differs.
        var categories = Array.Empty<string>();

        var andIds = Ids(Resolve(new ElementFilterDefinition(categories, new[] { rule }, ElementFilterLogic.And)));
        var orIds = Ids(Resolve(new ElementFilterDefinition(categories, new[] { rule }, ElementFilterLogic.Or)));

        await Assert.That(andIds).IsEquivalentTo(orIds);
        await Assert.That(andIds.Contains(_wall.Id.ToLong())).IsTrue();
        await Assert.That(andIds.Contains(_floor.Id.ToLong())).IsTrue();
    }

    [Test]
    public async Task MissingParameter_NotContains_MatchesAlikeInAndAndOr()
    {
        var rule = new ParameterEqualityRule(RoomBoundingName(), "zzz", ParameterRuleOperator.NotContains);
        var categories = Array.Empty<string>();

        var andIds = Ids(Resolve(new ElementFilterDefinition(categories, new[] { rule }, ElementFilterLogic.And)));
        var orIds = Ids(Resolve(new ElementFilterDefinition(categories, new[] { rule }, ElementFilterLogic.Or)));

        await Assert.That(andIds).IsEquivalentTo(orIds);
        await Assert.That(andIds.Contains(_floor.Id.ToLong())).IsTrue();
    }

    [Test]
    public async Task StringRule_Equals_DoesNotCompareNumerically()
    {
        using (var transaction = new Transaction(_document, "Set numeric mark"))
        {
            transaction.Start();
            _wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Set("10");
            transaction.Commit();
        }

        // OR runs the rule client-side; string comparison must treat «10» and «10.0» as different.
        var filter = new ElementFilterDefinition(
            Array.Empty<string>(),
            new[] { new ParameterEqualityRule(MarkName(), "10.0", ParameterRuleOperator.Equals) },
            ElementFilterLogic.Or);

        var resolution = Resolve(filter);

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task StringRule_Less_ComparesNumbersStoredAsText()
    {
        SetMarks(wallMark: "-3", floorMark: "10");

        var resolution = Resolve(WithRule(ParameterRuleOperator.Less, "0"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task StringRule_Greater_ComparesNumbersStoredAsText()
    {
        SetMarks(wallMark: "-3", floorMark: "10");

        // «10» is greater than 2 numerically, while the text comparison «10» < «2» would reverse it.
        var resolution = Resolve(WithRule(ParameterRuleOperator.Greater, "2"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _floor.Id.ToLong() });
    }

    [Test]
    public async Task StringRule_OrderingWithNonNumericValue_ReturnsWarning()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Less, "abc"));

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
        await Assert.That(resolution.Warning).IsNotNull();
        await Assert.That(resolution.Warning!.Contains("abc")).IsTrue();
    }

    [Test]
    public async Task PseudoElevationWithUnknownUnit_ReturnsEmptyWithWarning()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Equals, "2.1 m", "Верх Z"));

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
        await Assert.That(resolution.Warning).IsNotNull();
        await Assert.That(resolution.Warning!.Contains("единица")).IsTrue();
        await Assert.That(resolution.Warning!.Contains("Верх Z")).IsTrue();
    }

    [Test]
    public async Task PseudoElevationInMillimetres_Matches()
    {
        var boundingBox = _wall.get_BoundingBox(null)!;
        var basePoint = BasePoint.GetProjectBasePoint(_document).Position.Z;
        var bottomMillimetres = UnitUtils.ConvertFromInternalUnits(
            boundingBox.Min.Z - basePoint, UnitTypeId.Millimeters);

        var value = bottomMillimetres.ToString("R", CultureInfo.InvariantCulture) + " мм";
        var resolution = Resolve(WithRule(ParameterRuleOperator.Equals, value, "Низ Z"));

        await Assert.That(Ids(resolution).Contains(_wall.Id.ToLong())).IsTrue();
    }

    [Test]
    public async Task IntegerRuleGreaterThanPreviousValue_MatchesWall()
    {
        var current = _wall.FindParameter(BuiltInParameter.WALL_KEY_REF_PARAM)!.AsInteger();
        var resolution = Resolve(WithRule(
            ParameterRuleOperator.Greater,
            (current - 1).ToString(CultureInfo.InvariantCulture),
            KeyReferenceName()));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task IntegerRuleLessThanCurrentValue_DoesNotMatchWall()
    {
        var current = _wall.FindParameter(BuiltInParameter.WALL_KEY_REF_PARAM)!.AsInteger();
        var resolution = Resolve(WithRule(
            ParameterRuleOperator.Less,
            current.ToString(CultureInfo.InvariantCulture),
            KeyReferenceName()));

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PseudoNameEquals_MatchesTheWall()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Equals, _wall.Name, "Имя"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task PseudoCategoryEquals_MatchesTheWall()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Equals, _wall.Category.Name, "Категория"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task PseudoIdEquals_MatchesTheWall()
    {
        var resolution = Resolve(WithRule(
            ParameterRuleOperator.Equals,
            _wall.Id.ToLong().ToString(CultureInfo.InvariantCulture),
            "ИД"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task PseudoIdNotEquals_MatchesTheFloor()
    {
        var resolution = Resolve(WithRule(
            ParameterRuleOperator.NotEquals,
            _wall.Id.ToLong().ToString(CultureInfo.InvariantCulture),
            "ИД"));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _floor.Id.ToLong() });
    }

    [Test]
    public async Task ExcludedCategories_RemoveMatchesAndCountThem()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.NotEquals, "NoSuchMark"), "OST_Floors");

        // Unrestricted categories, rule «Марка <> NoSuchMark» keeps the wall and the floor;
        // excluding OST_Floors then drops exactly the floor.
        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
        await Assert.That(resolution.ExcludedCount).IsEqualTo(1);
    }

    [Test]
    public async Task AndLogic_IncompatibleRules_ReturnsEmpty()
    {
        var filter = new ElementFilterDefinition(
            new[] { "OST_Walls", "OST_Floors" },
            new[]
            {
                new ParameterEqualityRule(MarkName(), "Alpha"),
                new ParameterEqualityRule(MarkName(), "Beta")
            },
            ElementFilterLogic.And);

        var resolution = Resolve(filter);

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
    }

    [Test]
    public async Task OrLogic_SameIncompatibleRules_ReturnsBothElements()
    {
        var filter = new ElementFilterDefinition(
            new[] { "OST_Walls", "OST_Floors" },
            new[]
            {
                new ParameterEqualityRule(MarkName(), "Alpha"),
                new ParameterEqualityRule(MarkName(), "Beta")
            },
            ElementFilterLogic.Or);

        var resolution = Resolve(filter);

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong(), _floor.Id.ToLong() });
    }

    [Test]
    public async Task PresenceRule_MatchesEveryElementCarryingTheParameter()
    {
        var resolution = Resolve(WithRule(ParameterRuleOperator.Exists, string.Empty));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong(), _floor.Id.ToLong() });
    }

    [Test]
    public async Task PresenceRule_EmptyValueStillCounts()
    {
        // An extra wall with an empty «Марка»: a value operator would not match it, the presence
        // check must.
        Wall emptyMarkWall;
        using (var transaction = new Transaction(_document, "Add wall with an empty mark"))
        {
            transaction.Start();
            var level = (Level)_document.GetElement(_wall.LevelId);
            emptyMarkWall = Wall.Create(
                _document,
                Line.CreateBound(new XYZ(0, 10, 0), new XYZ(5, 10, 0)),
                level.Id,
                false);
            transaction.Commit();
        }

        var resolution = Resolve(WithRule(ParameterRuleOperator.Exists, string.Empty));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[]
        {
            _wall.Id.ToLong(),
            _floor.Id.ToLong(),
            emptyMarkWall.Id.ToLong()
        });
    }

    [Test]
    public async Task PresenceRule_ElementWithoutTheParameter_DoesNotMatch()
    {
        // «Базовая отметка» exists on walls only: the floor does not carry it.
        var resolution = Resolve(WithRule(ParameterRuleOperator.Exists, string.Empty, BaseOffsetName()));

        await Assert.That(Ids(resolution)).IsEquivalentTo(new[] { _wall.Id.ToLong() });
    }

    [Test]
    public async Task PresenceRule_MissingParameterInDocument_ReturnsWarning()
    {
        const string parameterName = "НетТакогоПараметраXYZ";
        var resolution = Resolve(WithRule(ParameterRuleOperator.Exists, string.Empty, parameterName));

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
        await Assert.That(resolution.Warning).IsNotNull();
        await Assert.That(resolution.Warning!.Contains(parameterName)).IsTrue();
    }

    [Test]
    public async Task MissingParameter_ReturnsEmptyWithWarning()
    {
        const string parameterName = "НетТакогоПараметраXYZ";
        var resolution = Resolve(WithRule(ParameterRuleOperator.Equals, "x", parameterName));

        await Assert.That(resolution.Elements.Count).IsEqualTo(0);
        await Assert.That(resolution.Warning).IsNotNull();
        await Assert.That(resolution.Warning!.Contains(parameterName)).IsTrue();
    }

    private FilterResolution Resolve(ElementFilterDefinition filter, params string[] excludedCategories)
    {
        var configuration = new AssignmentConfiguration(
            "Filter test",
            AssignmentScope.AllInProject,
            filter,
            excludedCategories,
            new[] { new AssignmentRule("Марка", "unused") });

        return new ElementFilterResolver().Resolve(_document, configuration);
    }

    /// <summary>Sets the «Марка» of the seeded wall and floor, the text parameter the rules read.</summary>
    private void SetMarks(string wallMark, string floorMark)
    {
        using var transaction = new Transaction(_document, "Set marks");
        transaction.Start();
        _wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Set(wallMark);
        _floor.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Set(floorMark);
        transaction.Commit();
    }

    private static ElementFilterDefinition Categories(params string[] categoryKeys)
    {
        return new ElementFilterDefinition(categoryKeys, Array.Empty<ParameterEqualityRule>());
    }

    private ElementFilterDefinition WithRule(
        ParameterRuleOperator @operator,
        string value,
        string? parameterName = null,
        double tolerance = ParameterEqualityRule.DefaultTolerance)
    {
        return new ElementFilterDefinition(
            new[] { "OST_Walls", "OST_Floors" },
            new[] { new ParameterEqualityRule(parameterName ?? MarkName(), value, @operator, tolerance) });
    }

    private static long[] Ids(FilterResolution resolution)
    {
        return resolution.Elements.Select(element => element.Id.ToLong()).OrderBy(id => id).ToArray();
    }

    private string MarkName() =>
        _wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Definition.Name;

    private string BaseOffsetName() =>
        _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!.Definition.Name;

    private string KeyReferenceName() =>
        _wall.FindParameter(BuiltInParameter.WALL_KEY_REF_PARAM)!.Definition.Name;

    private string RoomBoundingName() =>
        _wall.FindParameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING)!.Definition.Name;
}
