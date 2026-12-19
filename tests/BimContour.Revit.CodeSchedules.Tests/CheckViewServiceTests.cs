using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.CodeSchedules.Core.Classification;
using BimContour.Revit.CodeSchedules.Core.Schedules;
using BimContour.Revit.CodeSchedules.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.CodeSchedules.Tests;

/// <summary>
///     Revit API tests for <see cref="CheckViewService" />: a single-category position becomes a 3D
///     view whose inverse filter hides every element outside the type code parameter's value, and a
///     multi-category position becomes one view with one single-category filter per position
///     category (the type parameter is not filterable across a multi-category set, so no instance
///     parameter is needed). A position with a value filter gets the code rule and the value rule in
///     the same per-category filter. The fixture binds the type code parameter to walls and floors,
///     so the multi-category and partial-failure branches can be exercised.
/// </summary>
public sealed class CheckViewServiceTests : RevitApiTest
{
    private const string TypeCodeParameterName = "Demo_Код_типа_тест";
    private const string ValueParameterName = "Demo_Значение_тест";
    private const string FloorValueParameterName = "Demo_Значение_этажи_тест";
    private const string IntegerValueParameterName = "Demo_Значение_целое_тест";

    private const string SharedParameterFileHeader =
        "# This is a Revit shared parameter file.\r\n"
        + "# Do not edit manually.\r\n"
        + "*META\tVERSION\tMINVERSION\r\n"
        + "META\t2\t1\r\n";

    private readonly CheckViewService _service = new(new CategoryResolver(), NullLogger<CheckViewService>.Instance);

    private Document _document = null!;
    private string _sharedParameterFile = null!;
    private string? _previousSharedParameterFile;
    private ParameterElement _typeCode = null!;

    [Before(Test)]
    public void OpenModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        _previousSharedParameterFile = Application.SharedParametersFilename;
        _sharedParameterFile = Path.Combine(Path.GetTempPath(), $"BimContourCodeSchedules-{Guid.NewGuid():N}.txt");
        File.WriteAllText(_sharedParameterFile, SharedParameterFileHeader, Encoding.Unicode);
        Application.SharedParametersFilename = _sharedParameterFile;

        var file = Application.OpenSharedParameterFile()!;
        var group = file.Groups.Create("BimContour CodeSchedules Tests");
        var typeDefinition = group.Definitions.Create(
            new ExternalDefinitionCreationOptions(TypeCodeParameterName, SpecTypeId.String.Text));

        using var transaction = new Transaction(_document, "Test: bind check view code parameter");
        transaction.Start();
        _document.ParameterBindings.Insert(
            typeDefinition,
            Application.Create.NewTypeBinding(Categories(BuiltInCategory.OST_Walls, BuiltInCategory.OST_Floors)),
            GroupTypeId.Data);
        transaction.Commit();

        _typeCode = FindParameterElement(TypeCodeParameterName);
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

    [Test]
    public async Task Create_SingleCategoryPosition_ProducesViewWithInverseTypeCodeFilter()
    {
        var row = BuildRow("05.01.02", "Стены");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        await Assert.That(outcomes[0].Status)
            .IsEqualTo(CheckViewOutcomeStatus.Created)
            .Because(outcomes[0].Message);
        var view = FindView(row.ViewName);
        await Assert.That(view).IsNotNull();
        var filter = FindFilter(view!);
        await Assert.That(filter).IsNotNull();

        using (Assert.Multiple())
        {
            await Assert.That(view!.ViewType).IsEqualTo(ViewType.ThreeD);
            await Assert.That(view.GetFilters().Count).IsEqualTo(1);

            // The inverse rule hides the elements whose code differs, so the filter must be hidden.
            var filterId = view.GetFilters().First();
            await Assert.That(view.GetFilterVisibility(filterId)).IsFalse();
            await Assert.That(RuleParameterId(filter!)).IsEqualTo(_typeCode.Id);

            // Only the position's category stays visible: the filter shares it, other ones are hidden.
            await Assert.That(view.GetCategoryHidden(WallsCategoryId)).IsFalse();
            await Assert.That(view.GetCategoryHidden(DoorsCategoryId)).IsTrue();
            await Assert.That(outcomes[0].Message).IsEqualTo(string.Empty);
        }
    }

    [Test]
    public async Task Create_MultiCategoryPosition_ProducesFilterPerCategoryWithTypeCode()
    {
        var row = BuildRow("05.01.03", "Стены", "Перекрытия");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        await Assert.That(outcomes[0].Status)
            .IsEqualTo(CheckViewOutcomeStatus.Created)
            .Because(outcomes[0].Message);
        var view = FindView(row.ViewName);
        await Assert.That(view).IsNotNull();
        var filters = FindFilters(view!);
        var filterCategories = filters.Select(FilterCategory).ToList();

        using (Assert.Multiple())
        {
            await Assert.That(view!.ViewType).IsEqualTo(ViewType.ThreeD);

            // One single-category filter per position category: that is the only way the type
            // parameter stays filterable, so no multi-category instance parameter is involved.
            await Assert.That(filters.Count).IsEqualTo(2);
            await Assert.That(filterCategories.Contains(WallsCategoryId)).IsTrue();
            await Assert.That(filterCategories.Contains(FloorsCategoryId)).IsTrue();

            foreach (var filter in filters)
            {
                await Assert.That(view.GetFilterVisibility(filter.Id)).IsFalse();
                await Assert.That(RuleParameterId(filter)).IsEqualTo(_typeCode.Id);

                // The filter name carries the view name and the category: the stale-filter cleanup
                // and the repeat-run rebuild rely on this format.
                var categoryName = Category.GetCategory(_document, FilterCategory(filter))!.Name;
                await Assert.That(filter.Name).IsEqualTo(
                    row.ViewName + CheckViewFilterBuilder.FilterNameSeparator + categoryName);
            }

            await Assert.That(view.GetCategoryHidden(WallsCategoryId)).IsFalse();
            await Assert.That(view.GetCategoryHidden(FloorsCategoryId)).IsFalse();
            await Assert.That(view.GetCategoryHidden(DoorsCategoryId)).IsTrue();
            await Assert.That(outcomes[0].Message).IsEqualTo(string.Empty);
        }
    }

    [Test]
    public async Task Create_PositionCategoryNotFilterable_FiltersOtherCategoriesAndHidesTheRest()
    {
        // The type code parameter is bound to walls and floors, not to doors: the doors category of
        // the position cannot be filtered, so it is hidden and reported, while walls stay filtered.
        var row = BuildRow("05.01.04", "Стены", "Двери");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        await Assert.That(outcomes[0].Status)
            .IsEqualTo(CheckViewOutcomeStatus.Created)
            .Because(outcomes[0].Message);
        var view = FindView(row.ViewName);
        await Assert.That(view).IsNotNull();
        var filter = FindFilter(view!);
        await Assert.That(filter).IsNotNull();

        using (Assert.Multiple())
        {
            await Assert.That(view!.GetFilters().Count).IsEqualTo(1);
            await Assert.That(RuleParameterId(filter!)).IsEqualTo(_typeCode.Id);
            await Assert.That(view.GetCategoryHidden(WallsCategoryId)).IsFalse();
            await Assert.That(view.GetCategoryHidden(DoorsCategoryId)).IsTrue();

            // The row's tooltip explains why one position category is invisible. The category name
            // is the session-language one, so it is read from the document, not hard-coded.
            await Assert.That(outcomes[0].Message).Contains(DoorsCategoryName);
            await Assert.That(outcomes[0].Message).Contains("без фильтра");
        }
    }

    [Test]
    public async Task Create_MissingCodeParameter_ProducesViewWithoutFilter()
    {
        var row = BuildRow("05.01.05", "Стены");

        var outcomes = _service.CreateViews(_document, new[] { row }, "Нет такого параметра кода");

        var view = FindView(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.CreatedWithoutFilter);
            await Assert.That(outcomes[0].Message).Contains("не найден");
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.GetFilters().Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Create_ValueFilterPosition_ProducesFilterWithCodeAndValueRules()
    {
        var valueParameter = BindInstanceValueParameter(ValueParameterName, null, BuiltInCategory.OST_Walls);
        var (matchingWall, otherValueWall) = SeedValueWalls(
            "12.03", "Собственник (офис)", "МОП");
        var row = BuildValueRow("12.03", ValueParameterName, "Собственник (офис)", "Стены");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        await Assert.That(outcomes[0].Status)
            .IsEqualTo(CheckViewOutcomeStatus.Created)
            .Because(outcomes[0].Message);
        var view = FindView(row.ViewName);
        await Assert.That(view).IsNotNull();
        var filter = FindFilter(view!);
        await Assert.That(filter).IsNotNull();
        var elementFilter = filter!.GetElementFilter() as ElementParameterFilter;
        await Assert.That(elementFilter).IsNotNull();
        var invertedFilter = elementFilter!;
        var ruleParameters = invertedFilter.GetRules().Select(rule => rule.GetRuleParameter()).ToList();

        using (Assert.Multiple())
        {
            await Assert.That(view!.ViewType).IsEqualTo(ViewType.ThreeD);
            await Assert.That(view.GetFilters().Count).IsEqualTo(1);
            await Assert.That(view.GetFilterVisibility(view.GetFilters().First())).IsFalse();

            // The value view hides «not (code equals and value equals)»: both rules live in one
            // inverted filter, so only the elements of the code and the value stay visible.
            await Assert.That(ruleParameters).Count().IsEqualTo(2);
            await Assert.That(ruleParameters[0]).IsEqualTo(_typeCode.Id);
            await Assert.That(ruleParameters[1]).IsEqualTo(valueParameter.Id);

            // The inversion itself: the view hides the elements the filter accepts, so the wall of
            // the code and the value must be rejected by the filter and stays visible; the wall of
            // the code with another value is accepted by the filter and is hidden.
            await Assert.That(invertedFilter.PassesFilter(matchingWall)).IsFalse();
            await Assert.That(invertedFilter.PassesFilter(otherValueWall)).IsTrue();

            await Assert.That(view.GetCategoryHidden(WallsCategoryId)).IsFalse();
            await Assert.That(view.GetCategoryHidden(DoorsCategoryId)).IsTrue();
        }
    }

    [Test]
    public async Task Create_MultiCategoryValuePosition_ProducesFilterPerCategoryWithCodeAndValueRules()
    {
        var valueParameter = BindInstanceValueParameter(
            ValueParameterName, null, BuiltInCategory.OST_Walls, BuiltInCategory.OST_Floors);
        var row = BuildValueRow("12.07", ValueParameterName, "Собственник (офис)", "Стены", "Перекрытия");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        await Assert.That(outcomes[0].Status)
            .IsEqualTo(CheckViewOutcomeStatus.Created)
            .Because(outcomes[0].Message);
        var view = FindView(row.ViewName);
        await Assert.That(view).IsNotNull();
        var filters = FindFilters(view!);
        var filterCategories = filters.Select(FilterCategory).ToList();

        using (Assert.Multiple())
        {
            // Each position category gets its own code-and-value filter, so the type parameter
            // works in a multi-category value view as well.
            await Assert.That(filters.Count).IsEqualTo(2);
            await Assert.That(filterCategories.Contains(WallsCategoryId)).IsTrue();
            await Assert.That(filterCategories.Contains(FloorsCategoryId)).IsTrue();

            foreach (var filter in filters)
            {
                var ruleParameters = ((ElementParameterFilter)filter.GetElementFilter())
                    .GetRules()
                    .Select(rule => rule.GetRuleParameter())
                    .ToList();
                await Assert.That(ruleParameters).Count().IsEqualTo(2);
                await Assert.That(ruleParameters[0]).IsEqualTo(_typeCode.Id);
                await Assert.That(ruleParameters[1]).IsEqualTo(valueParameter.Id);
            }

            await Assert.That(view!.GetCategoryHidden(WallsCategoryId)).IsFalse();
            await Assert.That(view.GetCategoryHidden(FloorsCategoryId)).IsFalse();
            await Assert.That(view.GetCategoryHidden(DoorsCategoryId)).IsTrue();
        }
    }

    [Test]
    public async Task Create_ValueParameterNotFound_ProducesViewWithoutFilter()
    {
        var row = BuildValueRow("12.04", "Нет такого параметра значения", "Собственник (офис)", "Стены");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        var view = FindView(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.CreatedWithoutFilter);
            await Assert.That(outcomes[0].Message).Contains("не найден");
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.GetFilters().Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Create_ValueParameterNotFilterableForPositionCategories_ProducesViewWithoutFilter()
    {
        // The value parameter resolves, but it is bound to floors only: it cannot filter the walls
        // position, so the view is created without a filter.
        BindInstanceValueParameter(FloorValueParameterName, null, BuiltInCategory.OST_Floors);
        var row = BuildValueRow("12.05", FloorValueParameterName, "Собственник (офис)", "Стены");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        var view = FindView(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.CreatedWithoutFilter);
            await Assert.That(outcomes[0].Message).Contains("категориям позиции");
            await Assert.That(outcomes[0].Message).Contains("значению");
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.GetFilters().Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Create_ValueParameterNotText_ProducesViewWithoutFilter()
    {
        // The value parameter resolves and is filterable, but it stores integers: the value rule
        // cannot compare it with the text value of the table, so the view is created without a filter.
        BindInstanceValueParameter(
            IntegerValueParameterName, SpecTypeId.Int.Integer, BuiltInCategory.OST_Walls);
        var row = BuildValueRow("12.06", IntegerValueParameterName, "Собственник (офис)", "Стены");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        var view = FindView(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.CreatedWithoutFilter);
            await Assert.That(outcomes[0].Message).Contains("не текстовый");
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.GetFilters().Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Create_VitrazhiPosition_ProducesFilterPerFallbackCategoryWithTypeCode()
    {
        if (Category.GetCategory(_document, BuiltInCategory.OST_Curtain_Systems) is not null) return;

        // The position's «Витражи» falls back to panels and mullions: the type code parameter must
        // be filterable on exactly these categories, one filter per category.
        const string fallbackTypeParameterName = "Demo_Код_витражи_тест";
        var file = Application.OpenSharedParameterFile()!;
        var group = file.Groups.get_Item("BimContour CodeSchedules Tests");
        var definition = group.Definitions.Create(
            new ExternalDefinitionCreationOptions(fallbackTypeParameterName, SpecTypeId.String.Text));
        using (var transaction = new Transaction(_document, "Test: bind vitrazhi fallback parameter"))
        {
            transaction.Start();
            _document.ParameterBindings.Insert(
                definition,
                Application.Create.NewTypeBinding(Categories(
                    BuiltInCategory.OST_CurtainWallPanels,
                    BuiltInCategory.OST_CurtainWallMullions)),
                GroupTypeId.Data);
            transaction.Commit();
        }

        var row = BuildRow("09.02.03", "Витражи");

        var outcomes = _service.CreateViews(_document, new[] { row }, fallbackTypeParameterName);

        await Assert.That(outcomes[0].Status)
            .IsEqualTo(CheckViewOutcomeStatus.Created)
            .Because(outcomes[0].Message);
        var view = FindView(row.ViewName);
        await Assert.That(view).IsNotNull();
        var filters = FindFilters(view!);
        var filterCategories = filters.Select(FilterCategory).ToList();
        var fallbackParameterId = FindParameterElement(fallbackTypeParameterName).Id;

        using (Assert.Multiple())
        {
            await Assert.That(filters.Count).IsEqualTo(2);
            await Assert.That(filterCategories.Contains(PanelsCategoryId)).IsTrue();
            await Assert.That(filterCategories.Contains(MullionsCategoryId)).IsTrue();
            foreach (var filter in filters)
                await Assert.That(RuleParameterId(filter)).IsEqualTo(fallbackParameterId);

            await Assert.That(outcomes[0].Message).Contains("Витражи");
            await Assert.That(view!.GetCategoryHidden(PanelsCategoryId)).IsFalse();
            await Assert.That(view.GetCategoryHidden(MullionsCategoryId)).IsFalse();
            await Assert.That(view.GetCategoryHidden(DoorsCategoryId)).IsTrue();
        }
    }

    [Test]
    public async Task Create_ExistingUnfilteredView_RebuildsItWithFilters()
    {
        // The previous plugin version kept the view after the filter could not be built, so the model
        // may carry check views without filters. A repeat run must rebuild such a view instead of
        // reporting «Есть» and leaving it unfiltered.
        var row = BuildRow("05.01.06", "Стены");
        var first = _service.CreateViews(_document, new[] { row }, "Нет такого параметра кода");
        await Assert.That(first[0].Status).IsEqualTo(CheckViewOutcomeStatus.CreatedWithoutFilter);
        var legacyView = FindView(row.ViewName);
        await Assert.That(legacyView).IsNotNull();
        await Assert.That(legacyView!.GetFilters().Count).IsEqualTo(0);
        var legacyViewId = legacyView.Id.ToLong();

        var second = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        var rebuiltView = FindView(row.ViewName);
        await Assert.That(second[0].Status)
            .IsEqualTo(CheckViewOutcomeStatus.Created)
            .Because(second[0].Message);
        using (Assert.Multiple())
        {
            await Assert.That(second[0].Message).Contains("пересоздан");
            await Assert.That(rebuiltView).IsNotNull();
            await Assert.That(rebuiltView!.Id.ToLong()).IsNotEqualTo(legacyViewId);
            await Assert.That(_document.GetElement(legacyViewId.ToElementId())).IsNull();
            await Assert.That(rebuiltView.GetFilters().Count).IsEqualTo(1);
            await Assert.That(RuleParameterId(FindFilter(rebuiltView)!)).IsEqualTo(_typeCode.Id);
        }
    }

    [Test]
    public async Task Create_ExistingFilteredView_IsNotRecreated()
    {
        var row = BuildRow("05.01.07", "Стены");
        var first = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);
        await Assert.That(first[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
        var view = FindView(row.ViewName);
        await Assert.That(view).IsNotNull();
        var viewId = view!.Id.ToLong();
        var filterCount = view.GetFilters().Count;

        var second = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        var sameView = FindView(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(second[0].Status).IsEqualTo(CheckViewOutcomeStatus.AlreadyExists);
            await Assert.That(sameView).IsNotNull();
            await Assert.That(sameView!.Id.ToLong()).IsEqualTo(viewId);
            await Assert.That(sameView.GetFilters().Count).IsEqualTo(filterCount);
        }
    }

    [Test]
    public async Task Create_StaleFilters_AreDeletedBeforeCreation()
    {
        var row = BuildRow("05.01.08", "Стены");
        SeedStaleFilter(row.ViewName);
        SeedStaleFilter(row.ViewName + CheckViewFilterBuilder.FilterNameSeparator + WallsCategoryName);

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        var filters = _document.CollectElements()
            .OfClass<ParameterFilterElement>()
            .ToElements()
            .Cast<ParameterFilterElement>()
            .Where(filter => filter.Name.StartsWith(row.ViewName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        await Assert.That(outcomes[0].Status)
            .IsEqualTo(CheckViewOutcomeStatus.Created)
            .Because(outcomes[0].Message);
        using (Assert.Multiple())
        {
            // Exactly one filter remains: the view's own, named after the view and the category. Both
            // the legacy exact-name filter and an orphaned per-category filter were deleted first.
            await Assert.That(filters.Count).IsEqualTo(1);
            await Assert.That(filters[0].Name).IsEqualTo(
                row.ViewName + CheckViewFilterBuilder.FilterNameSeparator + WallsCategoryName);
        }
    }

    [Test]
    public async Task Create_MultiCategoryValuePosition_ValueParameterOnPartOfCategories_ProducesPartialFilters()
    {
        BindInstanceValueParameter(ValueParameterName, null, BuiltInCategory.OST_Walls);
        var row = BuildValueRow("12.08", ValueParameterName, "Собственник (офис)", "Стены", "Перекрытия");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        var view = FindView(row.ViewName);
        await Assert.That(view).IsNotNull();
        var filters = FindFilters(view!);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
            await Assert.That(outcomes[0].Message).Contains("по значению");
            await Assert.That(filters.Count).IsEqualTo(1);
            await Assert.That(FilterCategory(filters[0])).IsEqualTo(WallsCategoryId);
            await Assert.That(view!.GetCategoryHidden(FloorsCategoryId)).IsTrue();
        }
    }

    [Test]
    public async Task Create_ExistingUnfilteredView_StillUnfilterable_KeepsViewAndReason()
    {
        // The second run cannot build the filter either: the existing view must stay untouched (the
        // cleanup is rolled back) and the row must carry the reason in its tooltip.
        var row = BuildRow("05.01.09", "Стены");
        var first = _service.CreateViews(_document, new[] { row }, "Нет такого параметра кода");
        await Assert.That(first[0].Status).IsEqualTo(CheckViewOutcomeStatus.CreatedWithoutFilter);
        var view = FindView(row.ViewName);
        await Assert.That(view).IsNotNull();
        var viewId = view!.Id.ToLong();
        SeedStaleFilter(row.ViewName);

        var second = _service.CreateViews(_document, new[] { row }, "Нет такого параметра кода");

        var sameView = FindView(row.ViewName);
        var staleFilter = _document.CollectElements()
            .OfClass<ParameterFilterElement>()
            .ToElements()
            .Cast<ParameterFilterElement>()
            .FirstOrDefault(filter => filter.Name == row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(second[0].Status).IsEqualTo(CheckViewOutcomeStatus.AlreadyExists);
            await Assert.That(second[0].Message).Contains("не найден");
            await Assert.That(sameView).IsNotNull();
            await Assert.That(sameView!.Id.ToLong()).IsEqualTo(viewId);
            await Assert.That(sameView.GetFilters().Count).IsEqualTo(0);

            // The cleanup ran inside the rolled-back subtransaction: the stale filter is restored.
            await Assert.That(staleFilter).IsNotNull();
        }
    }

    [Test]
    public async Task Create_StaleFilterWithForeignSuffix_IsKept()
    {
        var row = BuildRow("05.01.10", "Стены");
        var foreignName = row.ViewName + CheckViewFilterBuilder.FilterNameSeparator + "Чужая категория";
        SeedStaleFilter(foreignName);

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        var foreign = _document.CollectElements()
            .OfClass<ParameterFilterElement>()
            .ToElements()
            .Cast<ParameterFilterElement>()
            .FirstOrDefault(filter => filter.Name == foreignName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.Created);
            await Assert.That(foreign).IsNotNull();
        }
    }

    [Test]
    public async Task Create_CodeParameterNotFilterableForPositionCategories_NamesPositionCategories()
    {
        // The type code parameter is bound to walls and floors, not doors: a doors-only position has
        // no filterable category. The reason must say so instead of the generic «not found».
        var row = BuildRow("05.01.11", "Двери");

        var outcomes = _service.CreateViews(_document, new[] { row }, TypeCodeParameterName);

        var view = FindView(row.ViewName);
        using (Assert.Multiple())
        {
            await Assert.That(outcomes[0].Status).IsEqualTo(CheckViewOutcomeStatus.CreatedWithoutFilter);
            await Assert.That(outcomes[0].Message).Contains("категориям позиции");
            await Assert.That(view).IsNotNull();
            await Assert.That(view!.GetFilters().Count).IsEqualTo(0);
        }
    }

    /// <summary>
    ///     Seeds a filter with the plugin's naming convention — the exact view name (the previous
    ///     version's naming) or the builder's «view name — category» form — so the stale-filter
    ///     cleanup has something to delete.
    /// </summary>
    private void SeedStaleFilter(string name)
    {
        using var transaction = new Transaction(_document, "Test: seed stale check view filter");
        transaction.Start();
        var rule = new FilterStringRule(
            new ParameterValueProvider(_typeCode.Id), new FilterStringEquals(), "старый код");
        ParameterFilterElement.Create(
            _document, name, new List<ElementId> { WallsCategoryId },
            new ElementParameterFilter(new FilterInverseRule(rule)));
        transaction.Commit();
    }

    private ElementId WallsCategoryId => BuiltInCategory.OST_Walls.ToCategory(_document)!.Id;

    private string WallsCategoryName => BuiltInCategory.OST_Walls.ToCategory(_document)!.Name;

    private ElementId FloorsCategoryId => BuiltInCategory.OST_Floors.ToCategory(_document)!.Id;

    private ElementId DoorsCategoryId => BuiltInCategory.OST_Doors.ToCategory(_document)!.Id;

    private string DoorsCategoryName => BuiltInCategory.OST_Doors.ToCategory(_document)!.Name;

    private ElementId PanelsCategoryId => BuiltInCategory.OST_CurtainWallPanels.ToCategory(_document)!.Id;

    private ElementId MullionsCategoryId => BuiltInCategory.OST_CurtainWallMullions.ToCategory(_document)!.Id;

    private CategorySet Categories(params BuiltInCategory[] builtInCategories)
    {
        var categories = Application.Create.NewCategorySet();
        foreach (var builtInCategory in builtInCategories)
            categories.Insert(builtInCategory.ToCategory(_document)!);

        return categories;
    }

    private ParameterElement FindParameterElement(string name)
        => _document.CollectElements().OfClass<ParameterElement>().ToElements()
            .Cast<ParameterElement>()
            .First(element => string.Equals(element.GetDefinition()?.Name, name, StringComparison.Ordinal));

    private static CheckViewSpec BuildRow(string code, params string[] categories)
    {
        var spec = new ScheduleSpec(
            "Спецификация " + code,
            code,
            "Описание",
            categories,
            Array.Empty<string>(),
            Array.Empty<string>());

        return CheckViewSpecBuilder.Build(new[] { spec })[0];
    }

    /// <summary>
    ///     Builds a value check view spec through the Core builder: the classifier table rows list one
    ///     paired value of the named parameter, so the spec's view is filtered by code and value.
    /// </summary>
    private static CheckViewSpec BuildValueRow(
        string code, string valueParameterName, string value, params string[] categories)
    {
        var classifierRows = categories
            .Select(category => new ClassifierRow(
                string.Empty,
                string.Empty,
                category,
                code,
                "Описание",
                new[] { new ClassifierFieldState(valueParameterName, true, value, isPaired: true) }))
            .ToArray();

        return CheckValueViewSpecBuilder.Build(new ClassifierTable("Общая", classifierRows, Array.Empty<string>()))[0];
    }

    /// <summary>
    ///     Binds an additional shared instance parameter in a local transaction, like the fallback
    ///     test does, so the value filter has a parameter to resolve. The parameter is text unless
    ///     another data type is passed.
    /// </summary>
    private ParameterElement BindInstanceValueParameter(
        string name, ForgeTypeId? dataType, params BuiltInCategory[] builtInCategories)
    {
        var file = Application.OpenSharedParameterFile()!;
        var group = file.Groups.get_Item("BimContour CodeSchedules Tests");
        var definition = group.Definitions.Create(
            new ExternalDefinitionCreationOptions(name, dataType ?? SpecTypeId.String.Text));

        using (var transaction = new Transaction(_document, "Test: bind value filter parameter"))
        {
            transaction.Start();
            _document.ParameterBindings.Insert(
                definition,
                Application.Create.NewInstanceBinding(Categories(builtInCategories)),
                GroupTypeId.Data);
            transaction.Commit();
        }

        return FindParameterElement(name);
    }

    /// <summary>
    ///     Seeds two walls of the code's wall type: the type code parameter carries the code, the
    ///     instance value parameter differs between the walls. The pair proves the inversion of the
    ///     view filter: the element satisfying both rules must be rejected by the filter.
    /// </summary>
    private (Wall Matching, Wall OtherValue) SeedValueWalls(string code, string value, string otherValue)
    {
        using (var transaction = new Transaction(_document, "Test: seed value filter walls"))
        {
            transaction.Start();

            var level = _document.CollectElements().OfClass<Level>().FirstOrDefault() as Level
                        ?? Level.Create(_document, 0);
            var matching = Wall.Create(
                _document, Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0)), level.Id, false);
            var otherValueWall = Wall.Create(
                _document, Line.CreateBound(new XYZ(0, 5, 0), new XYZ(5, 5, 0)), level.Id, false);

            // The type code parameter is written through each wall's type: both walls normally share
            // the document's default wall type, so the second write is a no-op of the same value.
            matching.WallType.FindParameter(TypeCodeParameterName)!.Set(code);
            otherValueWall.WallType.FindParameter(TypeCodeParameterName)!.Set(code);
            matching.FindParameter(ValueParameterName)!.Set(value);
            otherValueWall.FindParameter(ValueParameterName)!.Set(otherValue);

            transaction.Commit();

            return (matching, otherValueWall);
        }
    }

    private View? FindView(string name)
        => _document.CollectElements().OfClass<View>().ToElements()
            .Cast<View>()
            .FirstOrDefault(view => view.Name == name);

    private ParameterFilterElement? FindFilter(View view)
        => view.GetFilters().FirstOrDefault()?.ToElement<ParameterFilterElement>(_document);

    private List<ParameterFilterElement> FindFilters(View view)
        => view.GetFilters()
            .Select(id => id.ToElement<ParameterFilterElement>(_document))
            .OfType<ParameterFilterElement>()
            .ToList();

    /// <summary>The single category a filter covers; the service builds one filter per category.</summary>
    private static ElementId FilterCategory(ParameterFilterElement filter) => filter.GetCategories().Single();

    private static ElementId RuleParameterId(ParameterFilterElement filter)
    {
        var rule = ((ElementParameterFilter)filter.GetElementFilter()).GetRules().First();
        if (rule is FilterInverseRule inverse) rule = inverse.GetInnerRule();

        return rule.GetRuleParameter();
    }
}
