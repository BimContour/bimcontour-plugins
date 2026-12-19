using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.PanelToWall.Localization;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.PanelToWall.ViewModels;

/// <summary>
///     The «Настройки» tab: the names, classifiers and matching thresholds the plugin is tied to.
///     Values are stored in the module's <c>settings.json</c> and read again on every selection read
///     and run, so a change applies without restarting Revit; the «Витражи» table must be re-read
///     for new matching thresholds to take effect.
/// </summary>
/// <remarks>
///     Type names are selected from lists built from the active document (panel types present in
///     the model, single-layer basic wall types) instead of being typed by hand. The lists are
///     extended, never cleared, so the current selection is not lost when the document is rescanned.
///     The new wall type prefix remains a text field: it is not an existing Revit type, only a name
///     prefix to which the panel thickness is appended.
/// </remarks>
public sealed partial class SettingsTabViewModel : StatusViewModelBase
{
    private static readonly string[] StandardIfcClasses =
    {
        "IfcWall", "IfcWallStandardCase", "IfcCurtainWall", "IfcPlate", "IfcBuildingElementProxy"
    };

    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<SettingsTabViewModel> _logger;
    private string _fallbackNames = string.Join("; ", PanelToWallConstants.FallbackBaseWallTypeNames);

    [ObservableProperty] private string _targetPanelTypeName = PanelToWallConstants.DefaultTargetPanelTypeName;
    [ObservableProperty] private string _baseWallTypeName = PanelToWallConstants.DefaultBaseWallTypeName;
    [ObservableProperty] private string _newWallTypeNamePrefix = PanelToWallConstants.DefaultNewWallTypeNamePrefix;
    [ObservableProperty] private string _ifcExportAs = PanelToWallConstants.DefaultIfcExportAs;
    [ObservableProperty] private string _maxPanelGapText = PanelToWallConstants.DefaultMaxPanelGapMm.ToString("0.###", CultureInfo.CurrentCulture);
    [ObservableProperty] private string _aboveStartToleranceText = PanelToWallConstants.DefaultAboveStartToleranceMm.ToString("0.###", CultureInfo.CurrentCulture);
    [ObservableProperty] private string _verticalMullionThresholdText = PanelToWallConstants.DefaultVerticalMullionThresholdMm.ToString("0.###", CultureInfo.CurrentCulture);
    [ObservableProperty] private string _mullionBoundaryToleranceText = PanelToWallConstants.DefaultMullionBoundaryToleranceMm.ToString("0.###", CultureInfo.CurrentCulture);
    [ObservableProperty] private bool _ungroupGroups = PanelToWallConstants.DefaultUngroupGroups;

    /// <summary>Panel types found in the active document (plus the currently saved value).</summary>
    public ObservableCollection<string> AvailablePanelTypes { get; } = new();

    /// <summary>Single-layer basic wall types of the active document (plus the saved base/fallback names).</summary>
    public ObservableCollection<string> AvailableBaseWallTypes { get; } = new();

    /// <summary>
    ///     Name prefixes for the new wall type, derived from the document's single-layer walls
    ///     (a trailing thickness suffix such as «_240» is removed), plus the saved and default prefix.
    /// </summary>
    public ObservableCollection<string> AvailableTypeNamePrefixes { get; } = new();

    /// <summary>IFC classes offered for the new walls.</summary>
    public ObservableCollection<string> AvailableIfcClasses { get; } = new();

    /// <summary>Fallback base wall types as a checkbox list.</summary>
    public ObservableCollection<SelectableTypeOption> FallbackTypeOptions { get; } = new();

    /// <summary>Creates the tab and loads the stored settings.</summary>
    public SettingsTabViewModel(JsonSettingsStore<AppSettings> store, ILogger<SettingsTabViewModel> logger)
    {
        _store = store;
        _logger = logger;
        ApplySettings(Load());
        SeedTypeLists();
    }

    /// <summary>
    ///     Adds the type names of the active document to the selection lists. Called on the Revit
    ///     thread when the window opens; the lists keep the saved current values even when the
    ///     document has no matching type.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void RefreshTypeLists(UIApplication uiApplication)
    {
        try
        {
            var document = uiApplication.ActiveUIDocument?.Document;
            if (document is null) return;

            var panelTypes = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var panel in new FilteredElementCollector(document).OfClass(typeof(FamilyInstance)).OfType<Panel>())
            {
                var typeName = ReadTypeName(document, panel);
                if (!string.IsNullOrWhiteSpace(typeName)) panelTypes.Add(typeName);
            }

            var baseTypes = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var wallType in new FilteredElementCollector(document).OfClass(typeof(WallType)).Cast<WallType>())
            {
                var structure = wallType.GetCompoundStructure();
                if (wallType.Kind != WallKind.Basic || structure is null || structure.LayerCount != 1) continue;

                var typeName = wallType.Name?.Trim();
                if (!string.IsNullOrWhiteSpace(typeName)) baseTypes.Add(typeName!);
            }

            foreach (var typeName in panelTypes) AddIfMissing(AvailablePanelTypes, typeName);
            foreach (var typeName in baseTypes)
            {
                AddIfMissing(AvailableBaseWallTypes, typeName);
                AddIfMissing(AvailableTypeNamePrefixes, PrefixFromTypeName(typeName));
            }

            AddIfMissing(AvailablePanelTypes, TargetPanelTypeName);
            AddIfMissing(AvailableTypeNamePrefixes, PanelToWallConstants.DefaultNewWallTypeNamePrefix);
            AddIfMissing(AvailableTypeNamePrefixes, NewWallTypeNamePrefix);
            AddIfMissing(AvailableBaseWallTypes, BaseWallTypeName);
            foreach (var typeName in PanelToWallConstants.ParseBaseWallTypeFallbackNames(_fallbackNames))
                AddIfMissing(AvailableBaseWallTypes, typeName);
            AddIfMissing(AvailableIfcClasses, IfcExportAs);
            SyncFallbackOptions();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "PanelToWall: не удалось построить списки типов документа.");
        }
    }

    /// <summary>Writes the form to the module settings; invalid numbers are clamped to their limits.</summary>
    [RelayCommand]
    private void Save()
    {
        try
        {
            var settings = Load();
            settings.TargetPanelTypeName = OrDefault(TargetPanelTypeName, PanelToWallConstants.DefaultTargetPanelTypeName);
            settings.BaseWallTypeName = OrDefault(BaseWallTypeName, PanelToWallConstants.DefaultBaseWallTypeName);
            settings.BaseWallTypeFallbackNames = string.Join(
                "; ",
                FallbackTypeOptions.Where(option => option.IsSelected).Select(option => option.Name));
            settings.NewWallTypeNamePrefix = OrDefault(NewWallTypeNamePrefix, PanelToWallConstants.DefaultNewWallTypeNamePrefix);
            settings.IfcExportAs = OrDefault(IfcExportAs, PanelToWallConstants.DefaultIfcExportAs);
            settings.MaxPanelGapMm = ParseDouble(MaxPanelGapText, PanelToWallConstants.DefaultMaxPanelGapMm, 0, 1000);
            settings.AboveStartToleranceMm = ParseDouble(AboveStartToleranceText, PanelToWallConstants.DefaultAboveStartToleranceMm, 0, 100);
            settings.VerticalMullionThresholdMm = ParseDouble(VerticalMullionThresholdText, PanelToWallConstants.DefaultVerticalMullionThresholdMm, 1, 10000);
            settings.MullionBoundaryToleranceMm = ParseDouble(MullionBoundaryToleranceText, PanelToWallConstants.DefaultMullionBoundaryToleranceMm, 0, 100);
            settings.UngroupGroups = UngroupGroups;
            _store.Save(settings);

            // Show exactly what was written: a non-number or an out-of-range value is replaced with
            // its default/limit, so the fields never disagree with settings.json.
            ApplySettings(settings);
            SeedTypeLists();
            SetStatus(PanelToWallSettingsText.SavedStatusText, StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "PanelToWall: не удалось сохранить настройки.");
            SetStatus(
                string.Format(CultureInfo.CurrentCulture, PanelToWallSettingsText.SaveFailedFormatText, exception.Message),
                StatusMessageType.Error);
        }
    }

    private AppSettings Load()
    {
        try
        {
            return _store.Load() ?? new AppSettings();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "PanelToWall: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }

    private void ApplySettings(AppSettings settings)
    {
        TargetPanelTypeName = settings.TargetPanelTypeName;
        BaseWallTypeName = settings.BaseWallTypeName;
        _fallbackNames = settings.BaseWallTypeFallbackNames;
        NewWallTypeNamePrefix = settings.NewWallTypeNamePrefix;
        IfcExportAs = settings.IfcExportAs;
        MaxPanelGapText = settings.MaxPanelGapMm.ToString("0.###", CultureInfo.CurrentCulture);
        AboveStartToleranceText = settings.AboveStartToleranceMm.ToString("0.###", CultureInfo.CurrentCulture);
        VerticalMullionThresholdText = settings.VerticalMullionThresholdMm.ToString("0.###", CultureInfo.CurrentCulture);
        MullionBoundaryToleranceText = settings.MullionBoundaryToleranceMm.ToString("0.###", CultureInfo.CurrentCulture);
        UngroupGroups = settings.UngroupGroups;
        SyncFallbackSelection();
    }

    /// <summary>
    ///     Ensures the selection lists contain at least the saved values, so a ComboBox shows the
    ///     current type even when the document has no such type or no document is open yet.
    /// </summary>
    private void SeedTypeLists()
    {
        AddIfMissing(AvailablePanelTypes, TargetPanelTypeName);
        AddIfMissing(AvailableBaseWallTypes, BaseWallTypeName);
        AddIfMissing(AvailableTypeNamePrefixes, PanelToWallConstants.DefaultNewWallTypeNamePrefix);
        AddIfMissing(AvailableTypeNamePrefixes, NewWallTypeNamePrefix);
        foreach (var typeName in PanelToWallConstants.ParseBaseWallTypeFallbackNames(_fallbackNames))
            AddIfMissing(AvailableBaseWallTypes, typeName);
        foreach (var ifcClass in StandardIfcClasses) AddIfMissing(AvailableIfcClasses, ifcClass);
        AddIfMissing(AvailableIfcClasses, IfcExportAs);
        SyncFallbackOptions();
    }

    /// <summary>Adds missing fallback options; existing checkboxes keep the user's current state.</summary>
    private void SyncFallbackOptions()
    {
        var known = new HashSet<string>(
            FallbackTypeOptions.Select(option => option.Name),
            StringComparer.OrdinalIgnoreCase);
        foreach (var typeName in AvailableBaseWallTypes)
        {
            if (known.Contains(typeName)) continue;

            FallbackTypeOptions.Add(new SelectableTypeOption(
                typeName,
                ContainsFallbackName(typeName)));
        }
    }

    /// <summary>Reflects the saved fallback string in the checkbox list (after load or save).</summary>
    private void SyncFallbackSelection()
    {
        foreach (var option in FallbackTypeOptions)
            option.IsSelected = ContainsFallbackName(option.Name);
    }

    private bool ContainsFallbackName(string typeName)
        => PanelToWallConstants.ParseBaseWallTypeFallbackNames(_fallbackNames)
            .Any(name => string.Equals(name, typeName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Strips a trailing thickness suffix from a wall type name: «УТЕПЛИТЕЛЬ ЗА ПАНЕЛЯМИ_240» →
    ///     «УТЕПЛИТЕЛЬ ЗА ПАНЕЛЯМИ». Names without such a suffix are returned unchanged.
    /// </summary>
    private static string PrefixFromTypeName(string typeName)
    {
        var name = typeName.Trim();
        var match = Regex.Match(name, @"^(.*?)_\d+(?:[.,]\d+)?$");
        return match.Success && match.Groups[1].Value.Trim().Length > 0
            ? match.Groups[1].Value.Trim()
            : name;
    }

    private static string ReadTypeName(Document document, Element element)
    {
        try
        {
            return document.GetElement(element.GetTypeId())?.Name?.Trim() ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static void AddIfMissing(ObservableCollection<string> collection, string? value)
    {
        var name = value?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (collection.Any(item => string.Equals(item, name, StringComparison.OrdinalIgnoreCase))) return;

        collection.Add(name!);
    }

    private static string OrDefault(string? value, string fallback)
        => value is null || value.Trim().Length == 0 ? fallback : value.Trim();

    private static double ParseDouble(string? text, double fallback, double minimum, double maximum)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
            && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            return fallback;

        return Math.Min(Math.Max(value, minimum), maximum);
    }
}
