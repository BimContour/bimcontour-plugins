using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Writes an approved <see cref="WritePlan" /> into the model in one transaction. Codes go to
///     existing types where the planner chose a type write; diverging codes get a duplicated type
///     named «〈Имя〉 (код X)» and the elements are reassigned to it. A failure of one type or one
///     element is reported per row and does not abort the rest; only a transaction failure rolls the
///     whole pass back and reaches the caller.
/// </summary>
public sealed partial class CodeWriter
{
    private const string TransactionName = "AssignerClass: Назначение кодов";

    private readonly ILogger<CodeWriter> _logger;

    public CodeWriter(ILogger<CodeWriter> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    ///     Applies the plan on the Revit thread. The caller owns the API context; the transaction
    ///     starts and commits here.
    /// </summary>
    /// <param name="progress">
    ///     Optional progress sink, invoked after every processed type. Cheap volatile writes are
    ///     expected on the receiving side: this runs inside the transaction.
    /// </param>
    public ApplyResult Apply(
        Document document,
        WritePlan plan,
        string parameterName,
        Action<ProgressReport>? progress = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (plan is null) throw new ArgumentNullException(nameof(plan));

        var name = parameterName ?? string.Empty;
        var elementOutcomes = new Dictionary<long, (WriteStatus Status, string? Reason)>();
        var typeOutcomes = new Dictionary<string, (WriteStatus Status, string? Reason)>(StringComparer.Ordinal);

        // The type names only serve the « (код X)» names of duplicated types; a plan without
        // duplicates (the stub-code pass, for example) must not pay for the whole type scan.
        var typeNames = plan.TypeDuplicates.Count == 0
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : CollectTypeNames(document);
        var total = plan.TypeWrites.Count + plan.TypeDuplicates.Count;
        var processed = 0;
        Action<string>? report = progress is null
            ? null
            : message => progress(new ProgressReport(message, ++processed, total));
        int typesWritten;
        int typesDuplicated;

        _logger.LogInformation(
            "AssignerClass: запись кодов — параметр «{ParameterName}», записей в типы {TypeWrites}, дублей типов {TypeDuplicates}, строк плана {Rows}.",
            name, plan.TypeWrites.Count, plan.TypeDuplicates.Count, plan.Rows.Count);

        using var transaction = new Transaction(document, TransactionName);
        transaction.Start();
        try
        {
            typesWritten = WriteTypes(document, plan.TypeWrites, name, typeOutcomes, report);
            typesDuplicated = DuplicateTypes(
                document, plan.TypeDuplicates, name, typeNames, elementOutcomes, report);

            // The write loops are over: the commit is the last phase and Revit can surface a
            // warning dialog here — the bar must not sit at 100% pretending the run is done.
            report?.Invoke("Фиксация изменений…");
            transaction.Commit();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "AssignerClass: запись кодов отменена, транзакция откатывается.");

            // A failed commit is the only unrecoverable failure: nothing of the pass may stay in
            // the model, so the transaction is rolled back before the exception reaches the caller.
            if (transaction.GetStatus() == TransactionStatus.Started) transaction.RollBack();
            throw;
        }

        _logger.LogInformation(
            "AssignerClass: коды записаны — типов записано {TypesWritten}, дублей создано {TypesDuplicated}.",
            typesWritten, typesDuplicated);

        return new ApplyResult(
            BuildRowOutcomes(plan, elementOutcomes, typeOutcomes), typesWritten, typesDuplicated);
    }

    private int WriteTypes(
        Document document,
        IReadOnlyList<TypeWrite> writes,
        string parameterName,
        Dictionary<string, (WriteStatus Status, string? Reason)> typeOutcomes,
        Action<string>? report)
    {
        var written = 0;
        foreach (var write in writes)
        {
            if (WriteToType(document, write, parameterName, out var reason))
            {
                written++;
                typeOutcomes[write.TypeId] = (WriteStatus.WrittenToType, null);
            }
            else
            {
                typeOutcomes[write.TypeId] = (WriteStatus.Failed, reason);
            }

            report?.Invoke($"Запись кода: тип «{DisplayTypeName(document, write.TypeElementId)}»");
        }

        return written;
    }

    private int DuplicateTypes(
        Document document,
        IReadOnlyList<TypeDuplicate> duplicates,
        string parameterName,
        HashSet<string> typeNames,
        Dictionary<long, (WriteStatus Status, string? Reason)> elementOutcomes,
        Action<string>? report)
    {
        var duplicated = 0;
        foreach (var duplicate in duplicates)
        {
            if (DuplicateAndReassign(document, duplicate, parameterName, typeNames, elementOutcomes))
                duplicated++;

            report?.Invoke($"Дублирование типа: «{duplicate.BaseTypeName}»");
        }

        return duplicated;
    }

    private bool WriteToType(Document document, TypeWrite write, string parameterName, out string? reason)
    {
        try
        {
            var typeElement = write.TypeElementId.ToElementId().ToElement<ElementType>(document);
            if (typeElement is null)
            {
                reason = "Тип не найден в документе.";
                return false;
            }

            var parameter = FindWritableParameter(typeElement, parameterName, out reason);
            if (parameter is null) return false;

            if (!parameter.Set(write.Code))
            {
                reason = "Revit отклонил значение.";
                return false;
            }

            return true;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "AssignerClass: не удалось записать код в тип {TypeId}.", write.TypeId);
            reason = exception.Message;
            return false;
        }
    }

    /// <summary>
    ///     Duplicates the source type, writes the code into the duplicate and reassigns the planned
    ///     elements to it. Returns whether the duplicate was created; element failures are recorded
    ///     per element.
    /// </summary>
    private bool DuplicateAndReassign(
        Document document,
        TypeDuplicate duplicate,
        string parameterName,
        HashSet<string> typeNames,
        Dictionary<long, (WriteStatus Status, string? Reason)> elementOutcomes)
    {
        var duplicateType = CreateDuplicate(document, duplicate, parameterName, typeNames, elementOutcomes);
        if (duplicateType is null) return false;

        foreach (var elementId in duplicate.ElementIds)
            Reassign(document, elementId, duplicateType, elementOutcomes);

        return true;
    }

    /// <summary>
    ///     Duplicates the source type and writes the code into the duplicate. A failure removes the
    ///     orphan duplicate and is reported for every element of the group.
    /// </summary>
    private ElementType? CreateDuplicate(
        Document document,
        TypeDuplicate duplicate,
        string parameterName,
        HashSet<string> typeNames,
        Dictionary<long, (WriteStatus Status, string? Reason)> elementOutcomes)
    {
        ElementType duplicateType;
        try
        {
            var source = duplicate.TypeElementId.ToElementId().ToElement<ElementType>(document);
            if (source is null)
            {
                FailElements(duplicate, elementOutcomes, "Тип не найден в документе.");
                return null;
            }

            var typeName = UniqueTypeName(typeNames, duplicate.BaseTypeName, duplicate.Code);
            duplicateType = source.Duplicate(typeName);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "AssignerClass: не удалось дублировать тип {TypeId}.", duplicate.TypeId);
            FailElements(duplicate, elementOutcomes, exception.Message);
            return null;
        }

        // The duplicate inherits the parameter from its source; a missing one would mean the
        // parameter vanished between the snapshot and the write, so the orphan duplicate is removed.
        if (TryWriteCode(duplicateType, parameterName, duplicate.Code, out var reason)) return duplicateType;

        FailElements(duplicate, elementOutcomes, reason);
        DeleteType(document, duplicateType);
        return null;
    }

    private bool TryWriteCode(ElementType type, string parameterName, string code, out string? reason)
    {
        var parameter = FindWritableParameter(type, parameterName, out reason);
        if (parameter is null) return false;

        try
        {
            if (parameter.Set(code)) return true;

            reason = "Revit отклонил значение.";
            return false;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "AssignerClass: не удалось записать код в дубль типа {TypeName}.",
                SafeTypeName(type));
            reason = exception.Message;
            return false;
        }
    }

    private void Reassign(
        Document document,
        long elementId,
        ElementType targetType,
        Dictionary<long, (WriteStatus Status, string? Reason)> elementOutcomes)
    {
        try
        {
            var element = elementId.ToElementId().ToElement<Element>(document);
            if (element is null)
            {
                elementOutcomes[elementId] = (WriteStatus.Failed, "Элемент не найден в документе.");
                return;
            }

            // Raw API: changing the type of an element has no fluent wrapper. It may replace the
            // instance; the plan row keeps the original id as its key either way.
            element.ChangeTypeId(targetType.Id);
            elementOutcomes[elementId] = (WriteStatus.DuplicatedType, null);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "AssignerClass: не удалось переназначить элемент {ElementId} на тип «{TypeName}».",
                elementId, SafeTypeName(targetType));
            elementOutcomes[elementId] = (WriteStatus.Failed, exception.Message);
        }
    }

    private static Parameter? FindWritableParameter(Element typeElement, string parameterName, out string? reason)
    {
        var parameter = typeElement.FindParameter(parameterName);
        if (parameter is null)
        {
            reason = $"Нет параметра «{parameterName}» на типе.";
            return null;
        }

        if (parameter.IsReadOnly)
        {
            reason = $"Параметр «{parameterName}» доступен только для чтения.";
            return null;
        }

        if (parameter.StorageType != StorageType.String)
        {
            reason = $"Параметр «{parameterName}» не текстовый.";
            return null;
        }

        reason = null;
        return parameter;
    }

    private static void FailElements(
        TypeDuplicate duplicate,
        Dictionary<long, (WriteStatus Status, string? Reason)> elementOutcomes,
        string? reason)
    {
        foreach (var elementId in duplicate.ElementIds)
            elementOutcomes[elementId] = (WriteStatus.Failed, reason);
    }

    private void DeleteType(Document document, ElementType type)
    {
        try
        {
            document.Delete(type.Id);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "AssignerClass: не удалось удалить недописанный дубль типа «{TypeName}».",
                SafeTypeName(type));
        }
    }

}
