using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Planning;
using BimContour.Revit.LevelParameter.Models;
using BimContour.Revit.LevelParameter.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.LevelParameter.Tests;

/// <summary>
///     Revit API tests for <see cref="LevelViewService" /> and <see cref="CheckViewService" />: a floor
///     plan is created on the row's level and a 3D view is created isometrically, both carrying the
///     chosen template and the level's isolation filter. A template that controls the view filters is
///     copied per view (the view would otherwise ignore its own filter); a template that does not
///     control them receives the filter in the view itself. Without a template the view is created
///     like a check view — the filter alone. A view left without a filter by an earlier run receives
///     the filter instead of being recreated. The built-in «Комментарии» parameter stands in for a
///     text level parameter and the fixture's own shared numeric parameter for the numeric one the
///     fill supports.
/// </summary>
public sealed class LevelViewServiceTests : RevitApiTest
{
    private const string NumericLevelParameterName = "Demo_Этаж_тест";

    private const string SharedParameterFileHeader =
        "# This is a Revit shared parameter file.\r\n"
        + "# Do not edit manually.\r\n"
        + "*META\tVERSION\tMINVERSION\r\n"
        + "META\t2\t1\r\n";

    private readonly CheckViewService _checkViews = new(NullLogger<CheckViewService>.Instance);
    private readonly LevelViewService _service;

    private Document _document = null!;
    private Level _level = null!;
    private View _controllingPlanTemplate = null!;
    private View _freePlanTemplate = null!;
    private View _threeDTemplate = null!;
    private string _sharedParameterFile = null!;
    private string? _previousSharedParameterFile;

    public LevelViewServiceTests()
    {
        _service = new LevelViewService(_checkViews, NullLogger<LevelViewService>.Instance);
    }

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        using var transaction = new Transaction(_document, "Seed level view templates");
        transaction.Start();

        _level = _document.CollectElements().OfClass<Level>().ToElements().Cast<Level>().First();
        _controllingPlanTemplate = CreatePlanTemplate("Тестовый шаблон плана", controlsFilters: true);
        // A non-default detail level proves the copy inherits the user's template parameters.
        _controllingPlanTemplate.DetailLevel = ViewDetailLevel.Fine;
        _freePlanTemplate = CreatePlanTemplate("Свободный шаблон плана", controlsFilters: false);
        _threeDTemplate = CreateThreeDTemplate("Тестовый шаблон 3D", controlsFilters: true);

        transaction.Commit();

        BindNumericSharedParameter();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);

        Application.SharedParametersFilename = _previousSharedParameterFile ?? string.Empty;
        try
        {
            File.Delete(_sharedParameterFile);
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (IOException)
        {
        }
    }

    private void BindNumericSharedParameter()
    {
        _previousSharedParameterFile = Application.SharedParametersFilename;
        _sharedParameterFile = Path.Combine(Path.GetTempPath(), $"BimContourLevelParameter-{Guid.NewGuid():N}.txt");
        File.WriteAllText(_sharedParameterFile, SharedParameterFileHeader, Encoding.Unicode);
        Application.SharedParametersFilename = _sharedParameterFile;

        var file = Application.OpenSharedParameterFile()!;
        var group = file.Groups.Create("BimContour LevelParameter Tests");
        var definition = group.Definitions.Create(
            new ExternalDefinitionCreationOptions(NumericLevelParameterName, SpecTypeId.Number));

        using var transaction = new Transaction(_document, "Bind numeric level parameter");
        transaction.Start();
        _document.ParameterBindings.Insert(
            definition,
            Application.Create.NewInstanceBinding(Categories(BuiltInCategory.OST_Walls)),
            GroupTypeId.Data);
        transaction.Commit();
    }

    private CategorySet Categories(params BuiltInCategory[] builtInCategories)
    {
        var categories = Application.Create.NewCategorySet();
        foreach (var builtInCategory in builtInCategories)
            categories.Insert(Category.GetCategory(_document, new ElementId(builtInCategory)));

        return categories;
    }

    [Test]
    public async Task Create_ControllingTemplate_CreatesTemplateCopyWithFilter()
    {
        var row = PlanRow("План " + _level.Name);

        var outcomes = _service.CreateViews(
            _document, Option(_controllingPlanTemplate), LevelViewKind.FloorPlan, CommentsParameterName(), new[] { row });

        var view = FindView(row.ViewName);
        var copy = FindView(LevelViewPlanBuilder.TemplateCopyNameFor(row.ViewName));
        var filter = FindFilter(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.ViewType).IsEqualTo(ViewType.FloorPlan);
            await Assert.That(((ViewPlan)view).GenLevel.Id.ToLong()).IsEqualTo(_level.Id.ToLong());
            await Assert.That(copy).IsNotNull();
            await Assert.That(copy!.IsTemplate).IsTrue();
            await Assert.That(copy.DetailLevel).IsEqualTo(ViewDetailLevel.Fine);
            await Assert.That(view.DetailLevel).IsEqualTo(ViewDetailLevel.Fine);
            await Assert.That(view.ViewTemplateId.ToLong()).IsEqualTo(copy.Id.ToLong());
            await Assert.That(filter).IsNotNull();
            await Assert.That(copy.GetFilters().Count).IsEqualTo(1);
            await Assert.That(copy.GetFilterVisibility(filter!.Id)).IsFalse();
            await Assert.That(view.GetFilters().Contains(filter.Id)).IsTrue();

            // The user's template itself is never modified.
            await Assert.That(_controllingPlanTemplate.GetFilters().Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Create_NonControllingTemplate_AddsFilterToView()
    {
        var row = PlanRow("План " + _level.Name);

        var outcomes = _service.CreateViews(
            _document, Option(_freePlanTemplate), LevelViewKind.FloorPlan, CommentsParameterName(), new[] { row });

        var view = FindView(row.ViewName);
        var filter = FindFilter(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.ViewTemplateId.ToLong()).IsEqualTo(_freePlanTemplate.Id.ToLong());
            await Assert.That(filter).IsNotNull();
            await Assert.That(view.GetFilters().Count).IsEqualTo(1);
            await Assert.That(view.GetFilterVisibility(filter!.Id)).IsFalse();
            await Assert.That(FindView(LevelViewPlanBuilder.TemplateCopyNameFor(row.ViewName))).IsNull();
        }
    }

    [Test]
    public async Task Create_ThreeD_ProducesViewWithTemplateCopyAndFilter()
    {
        var row = PlanRow("3D " + _level.Name);

        var outcomes = _service.CreateViews(
            _document, Option(_threeDTemplate), LevelViewKind.ThreeD, CommentsParameterName(), new[] { row });

        var view = FindView(row.ViewName);
        var copy = FindView(LevelViewPlanBuilder.TemplateCopyNameFor(row.ViewName));
        var filter = FindFilter(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.ViewType).IsEqualTo(ViewType.ThreeD);
            await Assert.That(copy).IsNotNull();
            await Assert.That(copy!.IsTemplate).IsTrue();
            await Assert.That(view.ViewTemplateId.ToLong()).IsEqualTo(copy.Id.ToLong());
            await Assert.That(filter).IsNotNull();
            await Assert.That(copy.GetFilterVisibility(filter!.Id)).IsFalse();
        }
    }

    [Test]
    public async Task Create_NoTemplate_CreatesViewWithFilterOnly()
    {
        var row = PlanRow("3D " + _level.Name);

        var outcomes = _service.CreateViews(
            _document, null, LevelViewKind.ThreeD, CommentsParameterName(), new[] { row });

        var view = FindView(row.ViewName);
        var filter = FindFilter(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.ViewType).IsEqualTo(ViewType.ThreeD);
            await Assert.That(view.ViewTemplateId).IsEqualTo(ElementId.InvalidElementId);
            await Assert.That(view.GetFilters().Count).IsEqualTo(1);
            await Assert.That(view.GetFilterVisibility(filter!.Id)).IsFalse();
            await Assert.That(FindView(LevelViewPlanBuilder.TemplateCopyNameFor(row.ViewName))).IsNull();
        }
    }

    [Test]
    public async Task Create_MissingTemplate_FailsRowWithoutCreatingView()
    {
        var row = PlanRow("План " + _level.Name);

        var outcomes = _service.CreateViews(
            _document,
            new ViewTemplateOption(999_999_999L, "Отсутствующий шаблон"),
            LevelViewKind.FloorPlan,
            CommentsParameterName(),
            new[] { row });

        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Failed);
            await Assert.That(outcomes[0].Message).IsEqualTo("Шаблон вида «Отсутствующий шаблон» не найден.");
            await Assert.That(FindView(row.ViewName)).IsNull();
        }
    }

    [Test]
    public async Task Create_SecondRun_ReportsAlreadyExistsWithoutDuplicates()
    {
        var row = PlanRow("План " + _level.Name);
        var template = Option(_controllingPlanTemplate);

        var first = _service.CreateViews(
            _document, template, LevelViewKind.FloorPlan, CommentsParameterName(), new[] { row });
        var second = _service.CreateViews(
            _document, template, LevelViewKind.FloorPlan, CommentsParameterName(), new[] { row });

        var copyName = LevelViewPlanBuilder.TemplateCopyNameFor(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(first[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
            await Assert.That(second[0].Status).IsEqualTo(CheckViewOutcomeStatus.AlreadyExists);
            await Assert.That(CountViews(row.ViewName)).IsEqualTo(1);
            await Assert.That(CountViews(copyName)).IsEqualTo(1);
            await Assert.That(CountFilters(row.ViewName)).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Create_ApplyFilterDisabled_AssignsTemplateOnly()
    {
        var row = PlanRow("План " + _level.Name);

        var outcomes = _service.CreateViews(
            _document,
            Option(_controllingPlanTemplate),
            LevelViewKind.FloorPlan,
            CommentsParameterName(),
            new[] { row },
            applyFilter: false);

        var view = FindView(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
            await Assert.That(outcomes[0].Message).IsEqualTo(string.Empty);
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.ViewTemplateId.ToLong()).IsEqualTo(_controllingPlanTemplate.Id.ToLong());
            await Assert.That(view.GetFilters().Count).IsEqualTo(0);
            await Assert.That(FindView(LevelViewPlanBuilder.TemplateCopyNameFor(row.ViewName))).IsNull();
            await Assert.That(FindFilter(row.ViewName)).IsNull();
        }
    }

    [Test]
    public async Task Create_EmptyParameterName_CreatesViewWithoutFilter()
    {
        var row = PlanRow("План " + _level.Name);

        var outcomes = _service.CreateViews(
            _document, Option(_controllingPlanTemplate), LevelViewKind.FloorPlan, "  ", new[] { row });

        var view = FindView(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.CreatedWithoutFilter);
            await Assert.That(outcomes[0].Message).Contains("не указан");
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.ViewTemplateId.ToLong()).IsEqualTo(_controllingPlanTemplate.Id.ToLong());
            await Assert.That(view.GetFilters().Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Create_ThreeD_NumericParameter_CreatesFilterWithConvertedValue()
    {
        // Arrange
        CreateWall();
        var row = PlanRow("3D " + _level.Name, "-2");

        // Act
        var outcomes = _service.CreateViews(_document, null, LevelViewKind.ThreeD, NumericLevelParameterName, new[] { row });

        // Assert
        var view = FindView(row.ViewName);
        var filter = FindFilter(row.ViewName);
        var doubleRule = NumericRuleOf(filter);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created).Because(outcomes[0].Message);
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.GetFilters().Count).IsEqualTo(1);
            await Assert.That(view.GetFilterVisibility(filter!.Id)).IsFalse();
            await Assert.That(doubleRule).IsNotNull();
            await Assert.That(doubleRule!.RuleValue).IsEqualTo(-2.0).Within(1e-6);
        }
    }

    [Test]
    public async Task Create_ExistingUnfilteredLevelView_GetsFilterWithoutRecreating()
    {
        // Arrange
        CreateWall();
        var row = PlanRow("3D " + _level.Name, "-2");
        var existingViewId = SeedUnfilteredThreeDView(row.ViewName);

        // Act
        var outcomes = _service.CreateViews(_document, null, LevelViewKind.ThreeD, NumericLevelParameterName, new[] { row });

        // Assert
        var view = FindView(row.ViewName);
        var filter = FindFilter(row.ViewName);
        var doubleRule = NumericRuleOf(filter);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created).Because(outcomes[0].Message);
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.Id.ToLong()).IsEqualTo(existingViewId);
            await Assert.That(view.GetFilters().Count).IsEqualTo(1);
            await Assert.That(view.GetFilterVisibility(filter!.Id)).IsFalse();
            await Assert.That(doubleRule).IsNotNull();
        }
    }

    [Test]
    public async Task CheckViews_NumericParameter_CreatesFilterInsteadOfWholeModelView()
    {
        // Arrange
        CreateWall();
        var viewName = CheckViewPlanBuilder.ViewNameFor(_level.Name);
        var templateName = CheckViewPlanBuilder.TemplateNameFor(_level.Name);
        var row = new CheckViewPlanRow(_level.UniqueId, _level.Name, viewName, templateName, "-2");

        // Act
        var outcomes = _checkViews.CreateViews(_document, NumericLevelParameterName, new[] { row });

        // Assert
        var view = FindView(viewName);
        var filter = FindFilter(viewName);
        var template = FindView(templateName);
        var doubleRule = NumericRuleOf(filter);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created).Because(outcomes[0].Message);
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.GetFilters().Count).IsEqualTo(1);
            await Assert.That(view.GetFilterVisibility(filter!.Id)).IsFalse();
            await Assert.That(template).IsNotNull();
            await Assert.That(view.ViewTemplateId.ToLong()).IsEqualTo(template!.Id.ToLong());
            await Assert.That(doubleRule).IsNotNull();
            await Assert.That(doubleRule!.RuleValue).IsEqualTo(-2.0).Within(1e-6);
        }
    }

    [Test]
    public async Task CheckViews_ExistingUnfilteredView_GetsFilterWithoutRecreating()
    {
        // Arrange
        var viewName = CheckViewPlanBuilder.ViewNameFor(_level.Name);
        var templateName = CheckViewPlanBuilder.TemplateNameFor(_level.Name);
        var row = new CheckViewPlanRow(_level.UniqueId, _level.Name, viewName, templateName, "Проверка");
        var existingViewId = SeedUnfilteredThreeDView(viewName);

        // Act
        var outcomes = _checkViews.CreateViews(_document, CommentsParameterName(), new[] { row });

        // Assert
        var view = FindView(viewName);
        var filter = FindFilter(viewName);
        var template = FindView(templateName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.Id.ToLong()).IsEqualTo(existingViewId);
            await Assert.That(view.GetFilters().Count).IsEqualTo(1);
            await Assert.That(view.GetFilterVisibility(filter!.Id)).IsFalse();
            await Assert.That(template).IsNotNull();
            await Assert.That(view.ViewTemplateId.ToLong()).IsEqualTo(template!.Id.ToLong());
        }
    }

    private Wall CreateWall()
    {
        using var transaction = new Transaction(_document, "Seed wall");
        transaction.Start();
        var wall = Wall.Create(_document, Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0)), _level.Id, false);
        transaction.Commit();
        return wall;
    }

    private long SeedUnfilteredThreeDView(string viewName)
    {
        using var transaction = new Transaction(_document, "Seed unfiltered view");
        transaction.Start();
        var view = View3D.CreateIsometric(_document, FamilyTypeId(ViewFamily.ThreeDimensional));
        view.Name = viewName;
        view.ViewTemplateId = ElementId.InvalidElementId;
        transaction.Commit();
        return view.Id.ToLong();
    }

    private static FilterDoubleRule? NumericRuleOf(ParameterFilterElement? filter)
    {
        var elementFilter = filter?.GetElementFilter() as ElementParameterFilter;
        var inverse = elementFilter?.GetRules().FirstOrDefault() as FilterInverseRule;
        return inverse?.GetInnerRule() as FilterDoubleRule;
    }

    private View CreatePlanTemplate(string name, bool controlsFilters)
    {
        var plan = ViewPlan.Create(_document, FamilyTypeId(ViewFamily.FloorPlan), _level.Id);
        var template = plan.CreateViewTemplate();
        template.Name = name;
        SetFilterControl(template, controlsFilters);
        return template;
    }

    private View CreateThreeDTemplate(string name, bool controlsFilters)
    {
        var threeD = View3D.CreateIsometric(_document, FamilyTypeId(ViewFamily.ThreeDimensional));
        var template = threeD.CreateViewTemplate();
        template.Name = name;
        SetFilterControl(template, controlsFilters);
        return template;
    }

    /// <summary>
    ///     Makes the template control every parameter (including V/G filters) or leave the filters to
    ///     the view. All the other parameters stay controlled, so a scale set on the template travels
    ///     into the view copy.
    /// </summary>
    private static void SetFilterControl(View template, bool controlsFilters)
    {
        var nonControlled = controlsFilters
            ? new List<ElementId>()
            : new List<ElementId> { BuiltInParameter.VIS_GRAPHICS_FILTERS.ToElementId() };
        template.SetNonControlledTemplateParameterIds(nonControlled);
    }

    private LevelViewPlanRow PlanRow(string viewName) => PlanRow(viewName, "Проверка");

    private LevelViewPlanRow PlanRow(string viewName, string filterValue) =>
        new(_level.UniqueId, _level.Name, filterValue, viewName);

    private static string CommentsParameterName() =>
        LabelUtils.GetLabelFor(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);

    private static ViewTemplateOption Option(View template) => new(template.Id.ToLong(), template.Name);

    private ElementId FamilyTypeId(ViewFamily family) =>
        _document.CollectElements()
            .OfClass<ViewFamilyType>()
            .ToElements()
            .Cast<ViewFamilyType>()
            .First(candidate => candidate.ViewFamily == family)
            .Id;

    private int CountViews(string name) =>
        _document.CollectElements().OfClass<View>().ToElements().Count(view => view.Name == name);

    private int CountFilters(string name) =>
        _document.CollectElements().OfClass<ParameterFilterElement>().ToElements()
            .Count(filter => filter.Name == name);

    private View? FindView(string name) =>
        _document.CollectElements().OfClass<View>().ToElements()
            .Cast<View>()
            .FirstOrDefault(view => view.Name == name);

    private ParameterFilterElement? FindFilter(string name) =>
        _document.CollectElements().OfClass<ParameterFilterElement>().ToElements()
            .Cast<ParameterFilterElement>()
            .FirstOrDefault(filter => filter.Name == name);
}
