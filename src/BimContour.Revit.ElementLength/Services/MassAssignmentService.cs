using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ElementLength.Core.Definitions;
using BimContour.Revit.ElementLength.Core.Sections;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementLength.Services;

/// <summary>
///     The outcome of one mass assignment: counters over the processed elements, so the window can
///     summarize the write without a per-element result table.
/// </summary>
public sealed class MassAssignmentSummary
{
    /// <summary>The number of element types the value was actually written to.</summary>
    public int WrittenCount { get; set; }

    /// <summary>The number of elements that share a type the value was written to (its first member reports <see cref="WrittenCount" />).</summary>
    public int WrittenToTypeCount { get; set; }

    public int UnchangedCount { get; set; }

    /// <summary>The number of elements without a readable type id — the value has nowhere to go.</summary>
    public int NoTypeCount { get; set; }

    public int MissingParameterCount { get; set; }

    public int ReadOnlyCount { get; set; }

    public int FailedCount { get; set; }

    /// <summary>Whether anything needs the user's attention: failures and skipped elements.</summary>
    public bool HasProblems => FailedCount > 0 || MissingParameterCount > 0 || ReadOnlyCount > 0 || NoTypeCount > 0;

    /// <summary>The summary line the status bar shows after the run.</summary>
    public string Format()
    {
        var message = $"Записано в типоразмеров: {WrittenCount}, " +
                      $"получили «в тип»: {WrittenToTypeCount}, " +
                      $"без изменений: {UnchangedCount}, " +
                      $"без параметра: {MissingParameterCount}, " +
                      $"без типа: {NoTypeCount}, " +
                      $"только чтение: {ReadOnlyCount}, " +
                      $"ошибок: {FailedCount}.";
        return message;
    }
}

/// <summary>
///     Writes the assigned mass per running meter into the Double <em>type</em> parameter of every
///     member element of the given groups, once per element type: the type object is shared, so one
///     write changes every instance. The first member of a type reports the real outcome; when the
///     write happened, the rest of the type reports «Записано в тип». The per-document settings are
///     stored in the same transaction, so a rollback drops both the writes and the settings.
/// </summary>
public sealed class MassAssignmentService
{
    private const string TransactionName = "ElementLength: Назначение массы погонного метра";

    private static readonly ParameterValueConverter Converter = new();

    private readonly ILogger<MassAssignmentService> _logger;

    public MassAssignmentService(ILogger<MassAssignmentService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Writes every group's <see cref="SectionGroup.MassPerMeterValue" /> into the type parameter
    ///     and stores <paramref name="settings" /> in the document — all inside one transaction.
    /// </summary>
    public MassAssignmentSummary Assign(
        Document document,
        string parameterName,
        IReadOnlyList<SectionGroup> groups,
        ElementLengthSettings settings,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (parameterName is null) throw new ArgumentNullException(nameof(parameterName));
        if (groups is null) throw new ArgumentNullException(nameof(groups));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var summary = new MassAssignmentSummary();
        var total = groups.Where(group => group.MassPerMeterValue.HasValue).Sum(group => group.Count);

        using var transaction = new Transaction(document, TransactionName);
        transaction.Start();

        var processed = 0;
        foreach (var group in groups)
        {
            if (group.MassPerMeterValue is null) continue;

            var elements = ResolveElements(document, group);
            AssignGroup(document, elements, parameterName, group.MassPerMeterValue.Value, summary);
            processed += group.Count;
            progress?.Invoke(new ProgressReport($"Масса — {processed}/{total}", processed, total));
        }

        // The settings live inside the document, so they are stored in the same transaction as the
        // writes: a rollback drops both. A storage failure must not lose the writes.
        try
        {
            if (!new ElementLengthSettingsStore(document).Save(settings))
                _logger.LogWarning("ElementLength: настройки не сохранены в документе.");
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementLength: не удалось сохранить настройки в документе.");
        }

        // The write loop is over: the commit is the last phase and Revit can surface a warning
        // dialog here — the bar must not sit at 100% pretending the run is done.
        progress?.Invoke(new ProgressReport("Фиксация изменений…", total, total));
        transaction.Commit();

        if (transaction.GetStatus() != TransactionStatus.Committed)
        {
            // Revit resolved a failure with a rollback instead of throwing: the writes that had
            // reported success did not persist and become failures; the skip outcomes stay as they
            // were — nothing was written for those elements either way.
            _logger.LogWarning("ElementLength: транзакция назначения массы откачена Revit.");
            summary = new MassAssignmentSummary
            {
                FailedCount = summary.WrittenCount + summary.WrittenToTypeCount + summary.UnchangedCount,
                NoTypeCount = summary.NoTypeCount,
                MissingParameterCount = summary.MissingParameterCount,
                ReadOnlyCount = summary.ReadOnlyCount
            };
        }

        _logger.LogInformation(
            "ElementLength: назначение массы завершено — типоразмеров записано: {Written}, в тип: {WrittenToType}, без изменений: {Unchanged}, без параметра: {MissingParameter}, только чтение: {ReadOnly}, ошибок: {Failed}.",
            summary.WrittenCount, summary.WrittenToTypeCount, summary.UnchangedCount,
            summary.MissingParameterCount, summary.ReadOnlyCount, summary.FailedCount);

        return summary;
    }

    private static IReadOnlyList<Element> ResolveElements(Document document, SectionGroup group)
    {
        var elements = new List<Element>(group.Count);
        foreach (var id in group.ElementIds)
        {
            var element = id.ToElementId().ToElement<Element>(document);
            if (element is not null) elements.Add(element);
        }

        return elements;
    }

    /// <summary>
    ///     Writes the value once per element type: the members are grouped by <see cref="Element.GetTypeId" />,
    ///     the first member reports the real outcome, the rest report «Записано в тип».
    /// </summary>
    private static void AssignGroup(
        Document document,
        IReadOnlyList<Element> elements,
        string parameterName,
        double value,
        MassAssignmentSummary summary)
    {
        var membersByType = new Dictionary<ElementId, List<Element>>();
        foreach (var element in elements)
        {
            var typeId = element.GetTypeId();
            if (typeId is null || typeId == ElementId.InvalidElementId)
            {
                summary.NoTypeCount++;
                continue;
            }

            if (!membersByType.TryGetValue(typeId, out var members))
                membersByType[typeId] = members = new List<Element>();

            members.Add(element);
        }

        foreach (var pair in membersByType)
            AssignType(document, pair.Key, pair.Value, parameterName, value, summary);
    }

    private static void AssignType(
        Document document,
        ElementId typeId,
        List<Element> members,
        string parameterName,
        double value,
        MassAssignmentSummary summary)
    {
        var type = typeId.ToElement<Element>(document);
        var parameter = type?.FindParameter(parameterName);
        if (parameter is null)
        {
            summary.MissingParameterCount += members.Count;
            return;
        }

        if (parameter.IsReadOnly)
        {
            summary.ReadOnlyCount += members.Count;
            return;
        }

        var text = value.ToString("0.0###", CultureInfo.InvariantCulture);
        var conversion = Converter.ConvertConstant(text, parameter);
        if (conversion.Kind == WriteKind.Fail)
        {
            summary.FailedCount += members.Count;
            return;
        }

        // The no-change check runs on the stored value, so «28,60» equal to a stored 28.6 counts
        // as unchanged and nothing is rewritten.
        if (IsSameValue(parameter, conversion.Value))
        {
            summary.UnchangedCount += members.Count;
            return;
        }

        try
        {
            if (!WriteValue(parameter, conversion))
            {
                summary.FailedCount += members.Count;
                return;
            }
        }
        catch (Exception)
        {
            summary.FailedCount += members.Count;
            return;
        }

        summary.WrittenCount++;
        summary.WrittenToTypeCount += members.Count - 1;
    }

    private static bool WriteValue(Parameter parameter, ConversionResult conversion)
    {
        switch (conversion.Kind)
        {
            case WriteKind.TypedValue:
                return conversion.Value switch
                {
                    double number => parameter.Set(number),
                    _ => false
                };
            case WriteKind.SetValueString:
                return conversion.Value is string normalizedText && parameter.SetValueString(normalizedText);
            default:
                return false;
        }
    }

    private static bool IsSameValue(Parameter parameter, object? value)
    {
        if (value is not double number) return false;
        if (!parameter.HasValue) return false;

        var tolerance = 1e-9 * Math.Max(Math.Abs(parameter.AsDouble()), Math.Abs(number));
        return Math.Abs(parameter.AsDouble() - number) <= tolerance;
    }
}
