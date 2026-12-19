using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.WallByFace.Core.Parameters;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Copies the values of the configured parameters from the source element into every element the run
///     created for it. The user chooses what to copy and where in the «Параметры» step; the transfer runs
///     inside the run transaction right after the engines, so the values reach the model with the same
///     commit as the created elements.
/// </summary>
/// <remarks>
///     A source parameter is looked up on the element first and then on its type; a target parameter is
///     looked up on the created element first and then on its type, so instance and type parameters both
///     transfer. A type parameter belongs to the whole type: when several created elements share it (the
///     walls of one profile type, for instance), the last written value wins. Missing, read-only and
///     incompatible parameters are skipped and reported: a failed parameter must not discard a created
///     wall or profile.
/// </remarks>
public sealed class ParameterTransferService
{
    private readonly ILogger<ParameterTransferService> _logger;

    /// <summary>Creates the transfer service.</summary>
    /// <param name="logger">The plugin log.</param>
    public ParameterTransferService(ILogger<ParameterTransferService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Copies the configured parameters of the source element into the created elements of its row.
    ///     Must be called on the Revit thread inside the run transaction.
    /// </summary>
    /// <param name="document">The document of the run.</param>
    /// <param name="source">The source element the values are read from.</param>
    /// <param name="createdIds">The ids of the elements created for the source element.</param>
    /// <param name="mappings">The configured source → target parameter mappings.</param>
    public ParameterTransferReport Transfer(
        Document document,
        Element source,
        IReadOnlyList<long> createdIds,
        IReadOnlyList<ParameterMapping> mappings)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (createdIds is null) throw new ArgumentNullException(nameof(createdIds));

        var effective = Normalize(mappings);
        if (effective.Count == 0 || createdIds.Count == 0) return ParameterTransferReport.Empty;

        var copied = 0;
        var missed = 0;
        string? firstIssue = null;

        foreach (var createdId in createdIds)
        {
            if (!ElementIdCompat.TryCreate(createdId, out var elementId) || elementId is null) continue;

            var target = document.GetElement(elementId);
            if (target is null) continue;

            foreach (var mapping in effective)
            {
                if (TryCopy(source, target, mapping, out var issue))
                {
                    copied++;
                    continue;
                }

                missed++;
                firstIssue ??= issue;
            }
        }

        if (missed > 0)
        {
            _logger.LogWarning(
                "WallByFace: параметры исходного элемента {ElementId} перенесены не все: {Copied} скопировано, {Missed} пропущено; {Issue}",
                ElementIdCompat.ToLong(source.Id),
                copied,
                missed,
                firstIssue ?? string.Empty);
        }

        return new ParameterTransferReport(copied, missed, firstIssue);
    }

    /// <summary>
    ///     Drops empty rows and duplicate targets: two rows writing the same parameter would make the
    ///     result depend on the row order, so the first row wins and the duplicate is ignored.
    /// </summary>
    private static List<ParameterMapping> Normalize(IReadOnlyList<ParameterMapping>? mappings)
    {
        var result = new List<ParameterMapping>();
        if (mappings is null) return result;

        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mapping in mappings)
        {
            if (mapping is null || string.IsNullOrWhiteSpace(mapping.SourceName)) continue;
            if (!targets.Add(mapping.EffectiveTargetName)) continue;
            result.Add(mapping);
        }

        return result;
    }

    private static bool TryCopy(Element source, Element target, ParameterMapping mapping, out string? issue)
    {
        issue = null;

        var sourceParameter = FindParameter(source, mapping.SourceName, includeType: true);
        if (sourceParameter is null)
        {
            issue = "у исходного элемента нет параметра «" + mapping.SourceName + "»";
            return false;
        }

        var targetName = mapping.EffectiveTargetName;
        var targetParameter = FindParameter(target, targetName, includeType: true);
        if (targetParameter is null)
        {
            issue = "у созданного элемента нет параметра «" + targetName + "»";
            return false;
        }

        if (targetParameter.IsReadOnly)
        {
            issue = "параметр «" + targetName + "» у созданного элемента только для чтения";
            return false;
        }

        try
        {
            switch (sourceParameter.StorageType)
            {
                case StorageType.String:
                    targetParameter.Set(sourceParameter.AsString() ?? string.Empty);
                    return true;
                case StorageType.Integer:
                    targetParameter.Set(sourceParameter.AsInteger());
                    return true;
                case StorageType.Double:
                    targetParameter.Set(sourceParameter.AsDouble());
                    return true;
                case StorageType.ElementId:
                    var elementId = sourceParameter.AsElementId();
                    if (elementId is null || elementId == ElementId.InvalidElementId)
                    {
                        issue = "параметр «" + mapping.SourceName + "» у исходного элемента пуст";
                        return false;
                    }

                    targetParameter.Set(elementId);
                    return true;
                default:
                    issue = "параметр «" + mapping.SourceName + "» имеет неподдерживаемый тип";
                    return false;
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException exception)
        {
            issue = "Revit не принял значение параметра «" + targetName + "»: " + Describe(exception);
            return false;
        }
        catch (ArgumentException exception)
        {
            issue = "значение параметра «" + mapping.SourceName + "» не подходит для «" + targetName + "»: "
                    + Describe(exception);
            return false;
        }
    }

    /// <summary>
    ///     Finds a parameter by its visible name: on the element itself, and then on its type. The type
    ///     fallback lets a mapping transfer type parameters such as «Код по классификатору».
    /// </summary>
    private static Parameter? FindParameter(Element element, string name, bool includeType)
    {
        var parameter = element.LookupParameter(name);
        if (parameter is not null) return parameter;
        if (!includeType) return null;

        var typeId = element.GetTypeId();
        if (typeId is null || typeId == ElementId.InvalidElementId) return null;

        var type = element.Document.GetElement(typeId);
        return type?.LookupParameter(name);
    }

    private static string Describe(Exception exception) =>
        string.IsNullOrWhiteSpace(exception.Message) ? exception.GetType().Name : exception.Message;
}

/// <summary>The result of one row of the parameter transfer.</summary>
public readonly struct ParameterTransferReport
{
    /// <summary>An empty report: nothing was configured or nothing was created.</summary>
    public static ParameterTransferReport Empty => default;

    /// <summary>Creates the report.</summary>
    /// <param name="copied">The number of values written to the created elements.</param>
    /// <param name="missed">The number of configured mappings that could not be applied.</param>
    /// <param name="firstIssue">The first reason a mapping was skipped; empty when nothing was skipped.</param>
    public ParameterTransferReport(int copied, int missed, string? firstIssue)
    {
        Copied = copied;
        Missed = missed;
        FirstIssue = firstIssue;
    }

    /// <summary>The number of values written to the created elements.</summary>
    public int Copied { get; }

    /// <summary>The number of configured mappings that could not be applied.</summary>
    public int Missed { get; }

    /// <summary>The first reason a mapping was skipped; empty when nothing was skipped.</summary>
    public string? FirstIssue { get; }

    /// <summary>Tells whether any configured mapping was skipped.</summary>
    public bool HasProblems => Missed > 0;
}
