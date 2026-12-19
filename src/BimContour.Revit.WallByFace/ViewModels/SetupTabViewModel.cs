using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Core.ElementFilter;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.WallByFace.Core.Faces;
using BimContour.Revit.WallByFace.Core.Parameters;
using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Core.Targets;
using BimContour.Revit.WallByFace.Models;
using BimContour.Revit.WallByFace.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     The «Настройка» tab: the element filter, the target category and its type and level, the face or
///     edge rule, plus the two run commands. Revit reads and the build itself are posted to the Revit
///     thread.
/// </summary>
public sealed partial class SetupTabViewModel : ObservableObject
{
    private const string WallsStep3Hint =
        "Наружная/внутренняя грань: у стен — по наружной стороне самой стены; у остальных элементов — от центра отобранных элементов. Спереди/сзади/слева/справа — по осям +Y/−Y/+X/−X элемента. Для подшивок — направление нормали.";

    private readonly DocumentCatalogService _catalog;
    private readonly ElementFilterCollector _collector;
    private readonly ElementBuildService _builder;
    private readonly RevitTaskExecutor _revit;
    private readonly ResultsTabViewModel _results;
    private readonly ILogger<SetupTabViewModel> _logger;
    private readonly ICollectionView _categoriesView;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    /// <summary>The profile type chosen per target category, keyed by the <c>int</c> of <c>TargetKind</c>.</summary>
    private readonly Dictionary<int, long> _profileTypeIds = new();

    /// <summary>Every wall type read from the document — basic and curtain — before the mode filter.</summary>
    private readonly List<ElementTypeOption> _allWallTypes = new();

    /// <summary>Whether the target is being restored from the settings, so no document read is queued.</summary>
    private bool _suppressProfileTypeLoad;

    /// <summary>Whether the settings restore is setting the mode, so the wall type list is rebuilt at its end.</summary>
    private bool _isRestoringWallTypes;

    private UIApplication? _uiApplication;
    private Document? _document;

    /// <summary>Creates the setup tab.</summary>
    public SetupTabViewModel(
        DocumentCatalogService catalog,
        ElementFilterCollector collector,
        ElementBuildService builder,
        RevitTaskExecutor revit,
        ResultsTabViewModel results,
        ILogger<SetupTabViewModel> logger)
    {
        _catalog = catalog;
        _collector = collector;
        _builder = builder;
        _revit = revit;
        _results = results;
        _logger = logger;

        _categoriesView = CollectionViewSource.GetDefaultView(Categories);
        _categoriesView.Filter = FilterCategory;
    }

    /// <summary>Raised after a build, with the key of the document the elements went into.</summary>
    public event Action<string>? RunCompleted;

    /// <summary>The model categories the filter may use.</summary>
    public ObservableCollection<CategoryItemViewModel> Categories { get; } = new();

    /// <summary>
    ///     The category list of step 1: the same items filtered by <see cref="CategorySearchText" />, so a long
    ///     category list can be searched by name.
    /// </summary>
    public ICollectionView CategoriesView => _categoriesView;

    /// <summary>The search text of the category list of step 1: the list shows the matching categories only.</summary>
    [ObservableProperty]
    private string _categorySearchText = string.Empty;

    /// <summary>The parameter rules of the filter.</summary>
    public ObservableCollection<RuleRowViewModel> Rules { get; } = new();

    /// <summary>The target categories of a run: walls, or a profile category built by edges.</summary>
    public ObservableCollection<OptionItem> Targets { get; } = new(OptionCatalog.Targets);

    /// <summary>The edge rules of the profile targets.</summary>
    public ObservableCollection<OptionItem> EdgeModes { get; } = new(OptionCatalog.EdgeModes);

    /// <summary>What the walls are built from: the element faces or its edges as wall location curves.</summary>
    public ObservableCollection<OptionItem> WallBases { get; } = new(OptionCatalog.WallBases);

    /// <summary>The wall types that may be used for face walls.</summary>
    public ObservableCollection<ElementTypeOption> WallTypes { get; } = new();

    /// <summary>The levels the walls may be assigned to.</summary>
    public ObservableCollection<LevelOption> Levels { get; } = new();

    /// <summary>The type choices of the selected profile category.</summary>
    public ObservableCollection<ElementTypeOption> ProfileTypes { get; } = new();

    /// <summary>The face choices: the side of the building the walls go to, or the soffit direction.</summary>
    public ObservableCollection<OptionItem> FaceModes { get; } = new(OptionCatalog.FaceModes);

    /// <summary>The parameter name suggestions of the rules table.</summary>
    public ObservableCollection<string> ParameterNames { get; } = new();

    /// <summary>The operator choices of the rules table.</summary>
    public IReadOnlyList<OptionItem> OperatorChoices => OptionCatalog.Operators;

    /// <summary>The chosen target category: walls or a profile category.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWallsTarget))]
    [NotifyPropertyChangedFor(nameof(IsWallSweepTarget))]
    [NotifyPropertyChangedFor(nameof(ShowGeometryStep))]
    [NotifyPropertyChangedFor(nameof(Step1Hint))]
    [NotifyPropertyChangedFor(nameof(IsProfileTarget))]
    [NotifyPropertyChangedFor(nameof(IsWallEdgeBasis))]
    [NotifyPropertyChangedFor(nameof(ShowWallTypeControls))]
    [NotifyPropertyChangedFor(nameof(ProfileTypeLabel))]
    [NotifyPropertyChangedFor(nameof(ProfileTypeHint))]
    [NotifyPropertyChangedFor(nameof(Step3Title))]
    [NotifyPropertyChangedFor(nameof(Step3Hint))]
    [NotifyPropertyChangedFor(nameof(BuildButtonText))]
    [NotifyPropertyChangedFor(nameof(ShowDeleteSource))]
    [NotifyPropertyChangedFor(nameof(ShowWallFaceControls))]
    [NotifyPropertyChangedFor(nameof(ShowEdgeControls))]
    [NotifyPropertyChangedFor(nameof(WallTypeLabel))]
    [NotifyPropertyChangedFor(nameof(WallTypeHint))]
    private OptionItem? _selectedTarget;

    /// <summary>The chosen wall type.</summary>
    [ObservableProperty]
    private ElementTypeOption? _selectedWallType;

    /// <summary>The chosen level.</summary>
    [ObservableProperty]
    private LevelOption? _selectedLevel;

    /// <summary>The chosen type of the selected profile category.</summary>
    [ObservableProperty]
    private ElementTypeOption? _selectedProfileType;

    /// <summary>The chosen edge rule of the profile targets and of the wall edge basis.</summary>
    [ObservableProperty]
    private OptionItem? _selectedEdgeMode;

    /// <summary>The chosen wall basis: the element faces or its edges as wall location curves.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWallEdgeBasis))]
    [NotifyPropertyChangedFor(nameof(Step3Title))]
    [NotifyPropertyChangedFor(nameof(Step3Hint))]
    [NotifyPropertyChangedFor(nameof(ShowWallFaceControls))]
    [NotifyPropertyChangedFor(nameof(ShowEdgeControls))]
    [NotifyPropertyChangedFor(nameof(WallTypeLabel))]
    [NotifyPropertyChangedFor(nameof(WallTypeHint))]
    private OptionItem? _selectedWallBasis;

    /// <summary>The thickness of the profile wall the edge basis creates, in millimetres.</summary>
    [ObservableProperty]
    private string _edgeWallThicknessText =
        WallByFaceConstants.DefaultEdgeWallThicknessMm.ToString(CultureInfo.CurrentCulture);

    /// <summary>The parameter transfer rows: source parameter name → created element parameter name.</summary>
    public ObservableCollection<ParameterMappingRowViewModel> ParameterMappings { get; } = new();

    /// <summary>The chosen face choice: the side of the building or the soffit direction.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirectionAngleEnabled))]
    [NotifyPropertyChangedFor(nameof(WallTypeHint))]
    private OptionItem? _selectedFaceMode;

    /// <summary>Whether the chosen target is the walls target itself (its basis switch applies).</summary>
    public bool IsWallsTarget => CurrentTargetKind == TargetKind.Walls;

    /// <summary>Whether the created element is a wall sweep hosted on a wall («Выступающий профиль»).</summary>
    public bool IsWallSweepTarget => CurrentTargetKind == TargetKind.Fascia;

    /// <summary>Whether the created elements are profiles or wall sweeps — every target except walls.</summary>
    public bool IsProfileTarget => TargetText.IsProfile(CurrentTargetKind);

    /// <summary>Whether the walls are built along the element edges instead of its faces.</summary>
    public bool IsWallEdgeBasis => IsWallsTarget && CurrentWallBasis == WallBasis.Edges;

    /// <summary>Whether the face controls of the wall mode are shown.</summary>
    public bool ShowWallFaceControls => IsWallsTarget && !IsWallEdgeBasis;

    /// <summary>Whether the edge controls are shown: profile/contour edges or the wall edge basis.</summary>
    public bool ShowEdgeControls => IsProfileTarget || IsWallEdgeBasis;

    /// <summary>Whether the wall type and the level are shown (walls only).</summary>
    public bool ShowWallTypeControls => IsWallsTarget;

    /// <summary>Whether the third step (face or edge rule) is shown.</summary>
    public bool ShowGeometryStep => true;

    /// <summary>The label of the wall type combo box: the edge basis uses the type as the section base.</summary>
    public string WallTypeLabel => IsWallEdgeBasis ? "Базовый тип стены" : "Тип стены";

    /// <summary>The hint of the wall type combo box: which wall kinds the chosen basis and face mode accept.</summary>
    public string WallTypeHint
    {
        get
        {
            if (IsWallEdgeBasis)
                return "Для стен по кромкам из типа создаётся сечение «Выступающий профиль», поэтому доступны только базовые стены.";

            return IsDirectionFaceModeSelected
                ? "Для граней «Вниз» и «Вверх» Revit принимает только базовые стены. Для стены витража выберите наружную, внутреннюю или боковую грань."
                : "Для боковых граней доступны базовые стены и стены витража: витраж ставится осью по выбранной грани.";
        }
    }

    /// <summary>Whether the delete-source checkbox is offered: only the walls target replaces its sources.</summary>
    public bool ShowDeleteSource => IsWallsTarget;

    /// <summary>The label of the type combo box of the profile/sweep category; empty for walls.</summary>
    public string ProfileTypeLabel => CurrentTargetKind switch
    {
        TargetKind.Fascia => "Тип выступающего профиля",
        TargetKind.Gutter => "Тип желоба",
        TargetKind.SlabEdge => "Тип краевого выступа",
        _ => string.Empty
    };

    /// <summary>The hint of the first step: the wall sweep target needs a wall host, so the walls category.</summary>
    public string Step1Hint => IsWallSweepTarget
        ? "Для выступающего профиля отметьте «Стены», «Крыши» или «Ограждения»: на стене профиль ставится по её верху, у крыши и ограждения — по нижним кромкам/трассе на стены-основы."
        : "Категории и правила по параметрам, по которым отбираются элементы. Пустой список правил отбирает все элементы выбранных категорий.";

    /// <summary>The title of the second step: the target category and what it is built from.</summary>
    public string Step2Title => "Шаг 2. Что создавать";

    /// <summary>The title of the third step: the faces of walls or the edges of profiles.</summary>
    public string Step3Title => IsWallsTarget
        ? (IsWallEdgeBasis ? "Шаг 3. Кромки" : "Шаг 3. Грани")
        : "Шаг 3. Кромки";

    /// <summary>The hint of the third step: what the face or edge rule selects.</summary>
    public string Step3Hint => IsWallsTarget
        ? (IsWallEdgeBasis ? WallEdgeStep3Hint : WallsStep3Hint)
        : IsWallSweepTarget
            ? "«Нижние (карнизные) кромки» — профиль по нижнему контуру крыши; «Весь контур элемента» — по одной линии на каждый контур в плане, без дублей верхнего контура. У стены профиль по верху, у ограждения — по всей трассе."
            : ProfileStep3Hint;

    /// <summary>The text of the build button: walls and profiles are built differently.</summary>
    public string BuildButtonText => IsWallsTarget ? "Построить стены" : "Построить профили";

    /// <summary>
    ///     The hint of the profile type list: the wall-sweep target creates a type per source element, the
    ///     hosted profile targets use the chosen type as is.
    /// </summary>
    public string ProfileTypeHint => IsWallSweepTarget
        ? "Тип-шаблон: из него создаётся типоразмер с именем исходного элемента (профиль и параметры типа наследуются). Повторный прогон переиспользует этот тип."
        : "Типоразмер профиля из документа; форму профиля задаёт его профиль.";

    /// <summary>
    ///     Whether the angle field is meaningful: only the soffit direction modes measure a deviation
    ///     from a direction. The side modes pick the big wall-like faces and take no angle.
    /// </summary>
    public bool IsDirectionAngleEnabled => SelectedFaceMode is null || IsDirectionFaceModeSelected;

    /// <summary>The largest deviation of a face normal from the chosen direction, in degrees.</summary>
    [ObservableProperty]
    private string _maxAngleText = WallByFaceConstants.DefaultMaxAngleDegrees.ToString(CultureInfo.CurrentCulture);

    /// <summary>The smallest face area accepted, in square metres.</summary>
    [ObservableProperty]
    private string _minAreaText = WallByFaceConstants.DefaultMinAreaSquareMeters.ToString(CultureInfo.CurrentCulture);

    /// <summary>Whether the source elements are deleted after the walls are built.</summary>
    [ObservableProperty]
    private bool _deleteSourceElements;

    /// <summary>
    ///     Whether the «Расчёт периметра» step runs: the created elements whose «Demo_Периметр» stayed zero
    ///     after the parameter transfer get <c>2·a + 2·b</c> — the created element length and the width below.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPerimeterWidthEnabled))]
    private bool _calculatePerimeter;

    /// <summary>The width the perimeter of a created element is computed with, in millimetres.</summary>
    [ObservableProperty]
    private string _perimeterWidthText = "0";

    /// <summary>Whether the width field of the perimeter step applies.</summary>
    public bool IsPerimeterWidthEnabled => CalculatePerimeter;

    /// <summary>The status line under the buttons.</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>Whether the status line reports an error.</summary>
    [ObservableProperty]
    private bool _isError;

    /// <summary>Whether a long operation is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>The rule selected in the rules table, for the remove button.</summary>
    [ObservableProperty]
    private RuleRowViewModel? _selectedRule;

    private TargetKind CurrentTargetKind
    {
        get
        {
            var value = SelectedTarget?.Value ?? WallByFaceConstants.DefaultTargetKind;
            return Enum.IsDefined(typeof(TargetKind), value) ? (TargetKind)value : TargetKind.Walls;
        }
    }

    private WallBasis CurrentWallBasis
    {
        get
        {
            var value = SelectedWallBasis?.Value ?? WallByFaceConstants.DefaultWallBasis;
            return Enum.IsDefined(typeof(WallBasis), value) ? (WallBasis)value : WallBasis.Faces;
        }
    }

    private bool IsDirectionFaceModeSelected =>
        SelectedFaceMode?.Value is (int)FaceMode.Down or (int)FaceMode.Up;

    private string WallEdgeStep3Hint =>
        "Стена выбранного типа и уровня строится по горизонтальным кромкам элемента (по трассе ограждения), высота и отметка — по габаритам элемента. «Нижние» — оба конца на нижней отметке элемента, «Весь контур» — все невертикальные кромки.";

    private string ProfileStep3Hint
    {
        get
        {
            var host = CurrentTargetKind == TargetKind.SlabEdge ? "перекрытия" : "крыши";
            return $"{TargetText.Name(CurrentTargetKind)} — по кромкам {host}, по трассе ограждения — через служебные линии-основы; профиль удаляется вместе с основой. «Нижние» — оба конца на нижней отметке, «Весь контур» — все невертикальные кромки.";
        }
    }

    /// <summary>
    ///     Binds the tab to the document of the window: loads the catalogs and applies the stored
    ///     settings. Called from the command context, so document reads are allowed.
    /// </summary>
    public void Initialize(UIApplication uiApplication, AppSettings settings)
    {
        _uiApplication = uiApplication;
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null) return;

        var documentChanged = _document is null || !string.Equals(
            DocumentIdentity.Key(_document), DocumentIdentity.Key(document), StringComparison.Ordinal);
        _document = document;

        if (documentChanged)
        {
            LoadCatalogs(document);
            ApplySettings(settings);
        }
        else
        {
            // Wall types, levels and profile types are added or deleted in the model while the window
            // stays alive between ribbon clicks: every reopen has to see the current document. The
            // filter, the rules and the category checks stay as the user left them.
            RefreshWallTypesAndLevels(document);
        }

        // Initialize runs in the command's API context, so the type list of the selected target can be
        // read synchronously; a target picked in the window is read on the Revit thread instead.
        RefreshProfileTypes(document, CurrentTargetKind);

        _results.Attach(uiApplication);
    }

    /// <summary>
    ///     Rereads the wall types and the levels of the same document, keeping the user's choice when
    ///     it still exists. A reopened window must not show the types of the previous model state.
    /// </summary>
    private void RefreshWallTypesAndLevels(Document document)
    {
        var wallTypeId = SelectedWallType?.Id ?? 0;
        var levelId = SelectedLevel?.Id ?? 0;

        _allWallTypes.Clear();
        _allWallTypes.AddRange(_catalog.ListWallTypes(document));
        RefreshAvailableWallTypes(wallTypeId);

        Levels.Clear();
        foreach (var option in _catalog.ListLevels(document)) Levels.Add(option);
        SelectedLevel = Levels.FirstOrDefault(level => level.Id == levelId) ?? Levels.FirstOrDefault();
    }

    /// <summary>
    ///     Fills the wall type combo from the types the current basis and face mode accept. Curtain wall
    ///     types are offered for the side modes only. The chosen type stays selected when the new list
    ///     still contains it.
    /// </summary>
    private void RefreshAvailableWallTypes(long preferredId, bool reportUnavailable = false, bool keepCurrentWhenMissing = false)
    {
        var previous = SelectedWallType;
        var available = _allWallTypes.Where(IsWallTypeAvailable).ToList();

        WallTypes.Clear();
        foreach (var option in available) WallTypes.Add(option);

        var selected = WallTypes.FirstOrDefault(type => type.Id == preferredId)
                       ?? (keepCurrentWhenMissing ? WallTypes.FirstOrDefault(type => type.Id == previous?.Id) : null)
                       ?? WallTypes.FirstOrDefault();
        SelectedWallType = selected;

        if (!reportUnavailable || previous is not { IsCurtainWall: true }) return;
        if (selected is not null && selected.Id == previous.Id) return;

        StatusMessage = selected is null
            ? "Для выбранного режима нет подходящего типа стены."
            : "Тип «" + previous.Name + "» недоступен для выбранного режима — выбран тип «" + selected.Name + "».";
        IsError = false;
    }

    /// <summary>A curtain wall type is offered for the side modes only.</summary>
    private bool IsWallTypeAvailable(ElementTypeOption option) =>
        !option.IsCurtainWall || (CurrentWallBasis != WallBasis.Edges && !IsDirectionFaceModeSelected);

    /// <summary>
    ///     Rereads the type choices of a profile category and restores the type the user chose for that
    ///     category earlier. Must be called in the Revit API context, which <see cref="Initialize" />
    ///     runs in.
    /// </summary>
    private void RefreshProfileTypes(Document document, TargetKind kind)
    {
        ProfileTypes.Clear();
        SelectedProfileType = null;
        if (!TargetText.IsProfile(kind)) return;

        foreach (var option in _catalog.ListProfileTypes(document, kind)) ProfileTypes.Add(option);
        RestoreProfileTypeSelection(kind);
    }

    /// <summary>
    ///     Queues the document read that fills the type list of a target picked in the window: a combo
    ///     box callback runs outside the API context, so the read goes through the Revit task executor.
    /// </summary>
    private void RequestProfileTypes(TargetKind kind)
    {
        ProfileTypes.Clear();
        SelectedProfileType = null;

        var document = _document;
        if (document is null || !TargetText.IsProfile(kind)) return;

        _revit.Post(() =>
        {
            try
            {
                var options = _catalog.ListProfileTypes(document, kind);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    // The user may have switched the target or the document while the read was queued.
                    if (!ReferenceEquals(_document, document) || CurrentTargetKind != kind) return;

                    ProfileTypes.Clear();
                    foreach (var option in options) ProfileTypes.Add(option);
                    RestoreProfileTypeSelection(kind);
                });
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "WallByFace: не удалось прочитать типы профилей.");
            }
        });
    }

    /// <summary>Selects the remembered type of a profile category, or its first type when none is remembered.</summary>
    private void RestoreProfileTypeSelection(TargetKind kind)
    {
        _profileTypeIds.TryGetValue((int)kind, out var rememberedId);
        SelectedProfileType = ProfileTypes.FirstOrDefault(option => option.Id == rememberedId) ?? ProfileTypes.FirstOrDefault();
    }

    /// <summary>Stores the live tab state into the settings object.</summary>
    public AppSettings ApplyTo(AppSettings settings)
    {
        FilterDefinitionFactory.ApplyToSettings(BuildFilter(), settings);

        settings.TargetKind = SelectedTarget?.Value ?? WallByFaceConstants.DefaultTargetKind;
        settings.EdgeMode = SelectedEdgeMode?.Value ?? WallByFaceConstants.DefaultEdgeMode;
        settings.WallBasis = SelectedWallBasis?.Value ?? WallByFaceConstants.DefaultWallBasis;
        settings.ProfileTypeIds = new Dictionary<int, long>(_profileTypeIds);
        settings.WallTypeId = SelectedWallType?.Id ?? 0;
        settings.LevelId = SelectedLevel?.Id ?? 0;
        settings.FaceMode = SelectedFaceMode?.Value ?? WallByFaceConstants.DefaultFaceMode;
        settings.MaxAngleDegrees = ParseDouble(MaxAngleText, WallByFaceConstants.DefaultMaxAngleDegrees, 0, FaceRuleMaximumAngle);
        settings.MinAreaSquareMeters = ParseDouble(MinAreaText, WallByFaceConstants.DefaultMinAreaSquareMeters, 0, double.MaxValue);
        settings.DeleteSourceElements = DeleteSourceElements;
        settings.CalculatePerimeter = CalculatePerimeter;
        settings.PerimeterWidthMm = ParseDouble(PerimeterWidthText, 0, 0, 100000);
        settings.EdgeWallThicknessMm = ParseDouble(
            EdgeWallThicknessText,
            WallByFaceConstants.DefaultEdgeWallThicknessMm,
            1,
            500);
        settings.ParameterMappings = ParameterMappings
            .Where(row => !string.IsNullOrWhiteSpace(row.SourceName))
            .Select(row => new ParameterMapping(row.SourceName.Trim(), row.TargetName.Trim()))
            .ToList();
        return settings;
    }

    /// <summary>
    ///     Applies a saved preset to the live setup form: the filter categories and rules, the target
    ///     category, the wall type and level, the face or edge rule, the thickness and the parameter
    ///     transfer. The profile type list is re-read for the preset's target, so a preset saved in another
    ///     document selects the first available type instead of a stale id.
    /// </summary>
    /// <param name="settings">The saved run configuration.</param>
    public void ApplyPreset(AppSettings settings)
    {
        if (settings is null) return;

        ApplySettings(settings);
        RequestProfileTypes(CurrentTargetKind);
    }

    /// <summary>
    ///     Remembers the chosen profile type per category, so switching the target category and back
    ///     keeps the user's choice.
    /// </summary>
    partial void OnSelectedProfileTypeChanged(ElementTypeOption? value)
    {
        if (value is null || !IsProfileTarget) return;

        _profileTypeIds[(int)CurrentTargetKind] = value.Id;
    }

    /// <summary>
    ///     Rereads the type choices when the user picks another target category. The restore done from
    ///     the settings is suppressed: <see cref="Initialize" /> reads the list in the API context.
    /// </summary>
    partial void OnSelectedTargetChanged(OptionItem? value)
    {
        if (!_suppressProfileTypeLoad) RequestProfileTypes(CurrentTargetKind);
    }

    /// <summary>The new face mode narrows or widens the wall type list; an unavailable curtain type is replaced.</summary>
    partial void OnSelectedFaceModeChanged(OptionItem? value)
    {
        if (_isRestoringWallTypes) return;
        RefreshAvailableWallTypes(SelectedWallType?.Id ?? 0, reportUnavailable: true);
    }

    /// <summary>The new wall basis narrows or widens the wall type list; an unavailable curtain type is replaced.</summary>
    partial void OnSelectedWallBasisChanged(OptionItem? value)
    {
        if (_isRestoringWallTypes) return;
        RefreshAvailableWallTypes(SelectedWallType?.Id ?? 0, reportUnavailable: true);
    }

    /// <summary>Adds an empty filter rule.</summary>
    [RelayCommand]
    private void AddRule()
    {
        Rules.Add(new RuleRowViewModel(string.Empty, 0, string.Empty));
        SelectedRule = Rules[^1];
    }

    /// <summary>Removes the selected filter rule.</summary>
    [RelayCommand]
    private void RemoveRule()
    {
        if (SelectedRule is not null) Rules.Remove(SelectedRule);
    }

    /// <summary>Adds an empty parameter mapping row.</summary>
    [RelayCommand]
    private void AddParameterMapping() =>
        ParameterMappings.Add(new ParameterMappingRowViewModel(string.Empty, string.Empty));

    /// <summary>Removes the given parameter mapping row (the row button passes itself).</summary>
    [RelayCommand]
    private void RemoveParameterMapping(ParameterMappingRowViewModel? row)
    {
        if (row is not null) ParameterMappings.Remove(row);
    }

    /// <summary>Collects the elements the filter selects and shows them in the results tab.</summary>
    [RelayCommand]
    private void Scan() => Run(build: false);

    /// <summary>Collects the elements and builds the walls or the profiles by face or edge.</summary>
    [RelayCommand]
    private void Build() => Run(build: true);

    private void Run(bool build)
    {
        var document = _document;
        var uiApplication = _uiApplication;
        if (document is null || uiApplication is null)
        {
            StatusMessage = "Нет активного документа.";
            IsError = true;
            return;
        }

        if (!TryBuildFilter(out var filter))
        {
            return;
        }

        if (build && Rules.Count == 0 && Categories.All(category => !category.IsSelected))
        {
            StatusMessage = "Выберите хотя бы одну категорию.";
            IsError = true;
            return;
        }

        if (build && IsProfileTarget && !TryValidateProfileType())
        {
            return;
        }

        if (build && IsWallsTarget && !TryValidateWallChoice())
        {
            return;
        }

        if (build && CalculatePerimeter && ParseDouble(PerimeterWidthText, 0, 0, 100000) <= 0)
        {
            StatusMessage = "Укажите ширину для «Расчёта периметра», мм — больше нуля.";
            IsError = true;
            return;
        }

        var settings = ApplyTo(new AppSettings());
        var targetKind = (TargetKind)settings.TargetKind;
        var documentKey = DocumentIdentity.Key(document);
        var ownerHandle = uiApplication.MainWindowHandle;

        IsBusy = true;
        IsError = false;
        StatusMessage = build
            ? IsWallsTarget ? "Построение стен…" : "Построение профилей…"
            : "Поиск элементов…";

        _revit.Post(() =>
        {
            try
            {
                var elements = _collector.Collect(document, filter);
                if (!build)
                {
                    var preview = _builder.Preview(document, elements);
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        _results.ShowRows(preview, "Найдено элементов: " + preview.Count, documentKey);
                        _results.Attach(uiApplication);
                        IsBusy = false;
                        StatusMessage = $"Найдено элементов: {preview.Count}.";
                        IsError = preview.Count == 0;
                    });
                    return;
                }

                var rows = _builder.Build(document, elements, settings, ownerHandle);
                _dispatcher.InvokeIfNeeded(() =>
                {
                    var summary = BuildText.Summary(rows, targetKind);
                    _results.ShowRows(rows, summary, documentKey);
                    _results.Attach(uiApplication);
                    IsBusy = false;
                    StatusMessage = summary;
                    IsError = rows.Any(row => row.Status == BuildStatus.Error);
                    if (rows.Any(row => row.Status == BuildStatus.Built)) RunCompleted?.Invoke(documentKey ?? string.Empty);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "WallByFace: операция не удалась.");
                _dispatcher.InvokeIfNeeded(() =>
                {
                    IsBusy = false;
                    StatusMessage = exception.Message;
                    IsError = true;
                });
            }
        });
    }

    /// <summary>
    ///     Checks that the wall target has the wall type and the level to build with: both the face and the
    ///     edge basis need them, and a list without a type means the document has no type the mode accepts.
    /// </summary>
    private bool TryValidateWallChoice()
    {
        if (SelectedWallType is not null && SelectedLevel is not null
            && (!IsWallEdgeBasis || ParseDouble(EdgeWallThicknessText, 0, 0, 500) > 0))
        {
            return true;
        }

        StatusMessage = SelectedWallType is null
            ? "В документе нет подходящих типов стен для выбранного режима — создайте тип стены в Revit."
            : SelectedLevel is null
                ? "Выберите уровень для стен."
                : "Укажите толщину профиля больше нуля.";
        IsError = true;
        return false;
    }

    /// <summary>
    ///     Checks that a profile target has a type to build with; a category without any type in the
    ///     document is reported with the remedy instead of starting a run that can only fail.
    /// </summary>
    private bool TryValidateProfileType()
    {
        if (SelectedProfileType is not null) return true;

        var name = TargetText.Name(CurrentTargetKind);
        StatusMessage = ProfileTypes.Count == 0
            ? $"В документе нет типов категории «{name}» — создайте типоразмер в Revit."
            : "Выберите тип создаваемого элемента.";
        IsError = true;
        return false;
    }

    private bool TryBuildFilter(out ElementFilterDefinition filter)
    {
        filter = BuildFilter();
        if (filter.CategoryKeys.Count == 0)
        {
            StatusMessage = "Выберите хотя бы одну категорию.";
            IsError = true;
            return false;
        }

        if (Rules.Any(rule => string.IsNullOrWhiteSpace(rule.ParameterName)))
        {
            StatusMessage = "У каждого правила должен быть параметр.";
            IsError = true;
            return false;
        }

        return true;
    }

    private ElementFilterDefinition BuildFilter()
    {
        var categoryKeys = Categories
            .Where(category => category.IsSelected)
            .Select(category => category.Key)
            .ToList();

        var rules = Rules
            .Where(rule => !string.IsNullOrWhiteSpace(rule.ParameterName))
            .Select(rule => new ParameterEqualityRule(
                rule.ParameterName.Trim(),
                rule.Value?.Trim() ?? string.Empty,
                (ParameterRuleOperator)rule.OperatorValue))
            .ToList();

        return new ElementFilterDefinition(categoryKeys, rules, ElementFilterLogic.And);
    }

    private void LoadCatalogs(Document document)
    {
        Categories.Clear();
        foreach (var option in _catalog.ListCategories(document))
            Categories.Add(new CategoryItemViewModel(option, isSelected: false));

        _allWallTypes.Clear();
        _allWallTypes.AddRange(_catalog.ListWallTypes(document));

        Levels.Clear();
        foreach (var option in _catalog.ListLevels(document)) Levels.Add(option);
        SelectedLevel = Levels.FirstOrDefault();

        FaceModes.Clear();
        foreach (var option in OptionCatalog.FaceModes) FaceModes.Add(option);

        _isRestoringWallTypes = true;
        try
        {
            SelectedFaceMode = FaceModes.FirstOrDefault(option => option.Value == WallByFaceConstants.DefaultFaceMode)
                               ?? FaceModes.FirstOrDefault();
        }
        finally
        {
            _isRestoringWallTypes = false;
        }

        RefreshAvailableWallTypes(0);

        ParameterNames.Clear();
        foreach (var name in _catalog.ListParameterNames(document, Categories.Select(category => category.Key).ToList()))
            ParameterNames.Add(name);
    }

    private void ApplySettings(AppSettings settings)
    {
        foreach (var category in Categories)
            category.IsSelected = settings.CategoryKeys.Any(key =>
                string.Equals(key, category.Key, StringComparison.OrdinalIgnoreCase));

        Rules.Clear();
        foreach (var rule in settings.Rules)
            Rules.Add(new RuleRowViewModel(rule.ParameterName, rule.Operator, rule.Value));

        _profileTypeIds.Clear();
        if (settings.ProfileTypeIds is not null)
            foreach (var pair in settings.ProfileTypeIds) _profileTypeIds[pair.Key] = pair.Value;

        // The remembered profile types are loaded before the target: Initialize then rereads the types
        // of the selected category in the API context and restores the stored choice from the
        // dictionary, so no document read is queued from this property change.
        _suppressProfileTypeLoad = true;
        try
        {
            SelectedTarget = Targets.FirstOrDefault(option => option.Value == settings.TargetKind) ?? Targets.FirstOrDefault();
        }
        finally
        {
            _suppressProfileTypeLoad = false;
        }

        SelectedEdgeMode = EdgeModes.FirstOrDefault(option => option.Value == settings.EdgeMode) ?? EdgeModes.FirstOrDefault();
        _isRestoringWallTypes = true;
        try
        {
            SelectedWallBasis = WallBases.FirstOrDefault(option => option.Value == settings.WallBasis) ?? WallBases.FirstOrDefault();
            SelectedFaceMode = FaceModes.FirstOrDefault(option => option.Value == settings.FaceMode)
                               ?? FaceModes.FirstOrDefault();
        }
        finally
        {
            _isRestoringWallTypes = false;
        }

        RefreshAvailableWallTypes(settings.WallTypeId, keepCurrentWhenMissing: true);
        SelectedLevel = Levels.FirstOrDefault(level => level.Id == settings.LevelId) ?? SelectedLevel;

        MaxAngleText = settings.MaxAngleDegrees.ToString(CultureInfo.CurrentCulture);
        MinAreaText = settings.MinAreaSquareMeters.ToString(CultureInfo.CurrentCulture);
        DeleteSourceElements = settings.DeleteSourceElements;
        CalculatePerimeter = settings.CalculatePerimeter;
        PerimeterWidthText = settings.PerimeterWidthMm.ToString(CultureInfo.CurrentCulture);
        EdgeWallThicknessText = settings.EdgeWallThicknessMm.ToString(CultureInfo.CurrentCulture);

        ParameterMappings.Clear();
        foreach (var mapping in settings.ParameterMappings ?? new List<ParameterMapping>())
            ParameterMappings.Add(new ParameterMappingRowViewModel(mapping.SourceName, mapping.TargetName));
    }

    /// <summary>Re-filters the category list when the search text changes.</summary>
    partial void OnCategorySearchTextChanged(string value) => _categoriesView.Refresh();

    /// <summary>
    ///     Keeps the category whose localized name contains the search text (case-insensitive); an empty
    ///     search shows every category. The settings restore and the build read the whole collection, so
    ///     the filter only hides rows from the view.
    /// </summary>
    private bool FilterCategory(object item)
    {
        if (item is not CategoryItemViewModel category) return false;

        var search = CategorySearchText?.Trim();
        if (string.IsNullOrEmpty(search)) return true;

        return category.DisplayName.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }

    private const double FaceRuleMaximumAngle = 89;

    private static double ParseDouble(string text, double fallback, double minimum, double maximum)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
            && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return fallback;
        }

        return Math.Min(Math.Max(value, minimum), maximum);
    }
}
