using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Cutoff.Models;
using BimContour.Revit.Cutoff.Services;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Cutoff.Skills;

/// <summary>
///     Shared plumbing of the cutoff skills: the saved plugin settings, the levels and the option
///     the «Главное» tab uses, so a skill runs the same pipeline as the buttons.
/// </summary>
public abstract class CutoffSkillBase : IBimContourSkill, IBimContourSkillWithArguments
{
    /// <inheritdoc />
    public string Plugin => CutoffPlugin.DisplayName;

    /// <inheritdoc />
    public abstract string Id { get; }

    /// <inheritdoc />
    public abstract string Name { get; }

    /// <inheritdoc />
    public abstract string Description { get; }

    /// <inheritdoc />
    public abstract bool IsReadOnly { get; }

    /// <summary>The two arguments both cutoff skills read.</summary>
    public IReadOnlyList<BimContourSkillArgument> Arguments => new[]
    {
        new BimContourSkillArgument(
            "scope",
            BimContourSkillContext.Text(
                "internal, external или both; по умолчанию both.",
                "internal, external or both; both by default.")),
        new BimContourSkillArgument(
            "levelIds",
            BimContourSkillContext.Text(
                "Id уровней; по умолчанию все уровни проекта.",
                "Level ids; every project level by default."),
            isArray: true)
    };

    /// <inheritdoc />
    public abstract object Execute(UIApplication application, BimContourSkillArguments arguments);

    /// <summary>Runs the internal and/or external cutoff for the requested scope.</summary>
    protected static object RunScopes(
        Document document,
        AppSettings settings,
        IReadOnlyList<long> levelIds,
        string? scope,
        bool audit)
    {
        var levels = ResolveLevels(document, levelIds);
        if (levels.Count == 0)
            throw new InvalidOperationException(BimContourSkillContext.Text(
                "В проекте нет уровней: отсечки строятся по этажам.",
                "The project has no levels: cutoffs are built per floor."));

        var requested = string.IsNullOrWhiteSpace(scope) ? "both" : scope!.Trim().ToLowerInvariant();
        var runInternal = requested is "both" or "all" or "internal";
        var runExternal = requested is "both" or "all" or "external";
        if (!runInternal && !runExternal)
            throw new InvalidOperationException(BimContourSkillContext.Text(
                "scope должен быть internal, external или both.",
                "scope must be internal, external or both."));

        var result = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["scope"] = requested,
            ["audit"] = audit,
            ["levelIds"] = levels
        };

        if (runInternal)
            result["internal"] = audit
                ? SummarizeAudit(Host.GetService<InternalCutoffService>()
                    .Audit(document, CreateInternalOptions(settings, levels)))
                : SummarizeBuild(Host.GetService<InternalCutoffService>()
                    .Build(document, CreateInternalOptions(settings, levels)));

        if (runExternal)
            result["external"] = audit
                ? SummarizeAudit(Host.GetService<ExternalCutoffService>()
                    .Audit(document, CreateExternalOptions(settings, levels)))
                : SummarizeBuild(Host.GetService<ExternalCutoffService>()
                    .Build(document, CreateExternalOptions(settings, levels)));

        return result;
    }

    /// <summary>The active document; a skill without one cannot run.</summary>
    protected static Document RequireDocument(UIApplication application)
        => application.ActiveUIDocument?.Document
           ?? throw new InvalidOperationException(BimContourSkillContext.Text(
               "Откройте документ Revit, чтобы выполнить навык.",
               "Open a Revit document to run the skill."));

    private static AppSettings LoadSettings()
    {
        try
        {
            return Host.GetService<JsonSettingsStore<AppSettings>>().Load();
        }
        catch
        {
            return new AppSettings();
        }
    }

    private static IReadOnlyList<long> ResolveLevels(Document document, IReadOnlyList<long> requested)
    {
        if (requested.Count > 0) return requested;

        return new FilteredElementCollector(document)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .Select(level => ElementIdCompat.ToLong(level.Id))
            .Where(id => id > 0)
            .ToList();
    }

    private static InternalCutoffOptions CreateInternalOptions(AppSettings settings, IReadOnlyList<long> levelIds)
        => new()
        {
            LevelIds = levelIds,
            WallToleranceMm = settings.InternalWallToleranceMm,
            SupportToleranceMm = settings.InternalSupportToleranceMm,
            ReplaceExisting = settings.InternalReplaceExisting,
            DeduplicateInterstory = settings.InternalDeduplicateInterstory,
            ExcludeRoomNames = settings.InternalExcludeRoomNames,
            ExteriorFacadesOnly = settings.InternalExteriorFacadesOnly,
            ExcludeFacadeComments = string.IsNullOrWhiteSpace(settings.ExcludeFacadeComments)
                ? CutoffDefaults.ExcludedFacadeComment
                : settings.ExcludeFacadeComments.Trim(),
            HorizontalOnly = settings.InternalHorizontalOnly,
            WorksetName = string.IsNullOrWhiteSpace(settings.CutoffsWorksetName)
                ? CutoffDefaults.CutoffsWorksetName
                : settings.CutoffsWorksetName,
            EnableWorksharingIfNeeded = settings.EnableWorksharingIfNeeded
        };

    private static ExternalCutoffOptions CreateExternalOptions(AppSettings settings, IReadOnlyList<long> levelIds)
        => new()
        {
            FacadeLinkNameContains = settings.FacadeLinkNameContains?.Trim() ?? string.Empty,
            FacadeCode = string.IsNullOrWhiteSpace(settings.FacadeCode)
                ? CutoffDefaults.FacadeCode
                : settings.FacadeCode.Trim(),
            LevelIds = levelIds,
            ReplaceExisting = settings.ExternalReplaceExisting,
            OutsideOffsetMm = settings.ExternalOutsideOffsetMm,
            InsideOffsetMm = settings.ExternalInsideOffsetMm,
            ExcludeFacadeComments = string.IsNullOrWhiteSpace(settings.ExcludeFacadeComments)
                ? CutoffDefaults.ExcludedFacadeComment
                : settings.ExcludeFacadeComments.Trim(),
            WorksetName = string.IsNullOrWhiteSpace(settings.CutoffsWorksetName)
                ? CutoffDefaults.CutoffsWorksetName
                : settings.CutoffsWorksetName,
            EnableWorksharingIfNeeded = settings.EnableWorksharingIfNeeded
        };

    private static object SummarizeBuild(CutoffBuildResult result)
        => new
        {
            floors = result.Floors.Select(floor => new
            {
                bottomMm = floor.BottomZMm,
                status = floor.Status.ToString(),
                planned = floor.Planned,
                created = floor.Created,
                error = floor.Error
            }),
            elements = result.Elements,
            lengthMm = result.NativeLengthMm,
            orientationFailures = result.OrientationFailures,
            warningsBefore = result.WarningsBefore,
            warningsAfter = result.WarningsAfter,
            messages = result.Messages
        };

    private static object SummarizeAudit(CutoffAuditResult result)
        => new
        {
            floorCount = result.FloorCount,
            segmentCount = result.Segments.Count,
            totalLengthMm = result.TotalLengthMm,
            excluded = result.Excluded,
            floors = result.Floors.Select(floor => new
            {
                level = floor.LevelName,
                bottomMm = floor.BottomZMm,
                sources = floor.SourceCount,
                segments = floor.Segments,
                lengthMm = floor.LengthMm
            }),
            messages = result.Messages
        };

    /// <summary>Settings accessor for the skills: the same store the «Настройки» tab writes.</summary>
    protected static AppSettings ReadSettings() => LoadSettings();
}

/// <summary>Builds the fire cutoffs on the Revit thread, exactly as the «Построить» buttons do.</summary>
public sealed class CutoffBuildSkill : CutoffSkillBase
{
    private static readonly LocalizedText NameText = new("Построить отсечки", "Build fire cutoffs");
    private static readonly LocalizedText DescriptionText = new(
        "Строит внутреннюю и внешнюю пожарные отсечки по сохранённым настройкам плагина. Аргументы: scope — internal, external или both (по умолчанию both); levelIds — массив id уровней (по умолчанию все уровни проекта). Помещения должны быть подготовлены шагами 1–2 в окне плагина.",
        "Builds the internal and external fire cutoffs with the plugin's saved settings. Arguments: scope — internal, external or both (default both); levelIds — array of level ids (default: every project level). Rooms must be prepared with steps 1–2 of the plugin window.");

    /// <inheritdoc />
    public override string Id => "cutoff.build";

    /// <inheritdoc />
    public override string Name => NameText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public override string Description => DescriptionText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public override bool IsReadOnly => false;

    /// <inheritdoc />
    public override object Execute(UIApplication application, BimContourSkillArguments arguments)
        => RunScopes(
            RequireDocument(application),
            ReadSettings(),
            arguments.GetInt64List("levelIds"),
            arguments.GetString("scope"),
            audit: false);
}

/// <summary>Audits the cutoffs without changing the model: the same analysis as the «Проверить» buttons.</summary>
public sealed class CutoffAuditSkill : CutoffSkillBase
{
    private static readonly LocalizedText NameText = new("Проверить отсечки", "Audit fire cutoffs");
    private static readonly LocalizedText DescriptionText = new(
        "Проверяет внутреннюю и внешнюю пожарные отсечки по сохранённым настройкам плагина, не изменяя модель. Аргументы: scope — internal, external или both (по умолчанию both); levelIds — массив id уровней (по умолчанию все уровни проекта).",
        "Audits the internal and external fire cutoffs with the plugin's saved settings without changing the model. Arguments: scope — internal, external or both (default both); levelIds — array of level ids (default: every project level).");

    /// <inheritdoc />
    public override string Id => "cutoff.audit";

    /// <inheritdoc />
    public override string Name => NameText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public override string Description => DescriptionText.Resolve(BimContourSkillContext.IsRussian);

    /// <inheritdoc />
    public override bool IsReadOnly => true;

    /// <inheritdoc />
    public override object Execute(UIApplication application, BimContourSkillArguments arguments)
        => RunScopes(
            RequireDocument(application),
            ReadSettings(),
            arguments.GetInt64List("levelIds"),
            arguments.GetString("scope"),
            audit: true);
}
