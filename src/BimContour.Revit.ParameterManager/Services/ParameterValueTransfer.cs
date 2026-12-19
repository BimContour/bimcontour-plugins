using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.ParameterManager.Services;

/// <summary>
///     Copies one parameter value across source/target element pairs and reports the outcome as a
///     result row. The value conversion happens in <see cref="ParameterValueConverter" />, so values
///     carrying units or locale separators are converted instead of rejected.
/// </summary>
/// <remarks>
///     A target parameter bound to the element type is written once per type, not per pair: the type
///     is shared by all its instances, so per-pair writes would fight over the value, an empty source
///     would wipe the type for every instance, and conflicting values would surface as commit-time
///     Revit failures. The engine defers type-bound targets with <see cref="ApplyPairOrDefer" /> and
///     flushes them per type with <see cref="ApplyTypeGroup" />: one equal value is written once,
///     conflicting values fail with a reason instead of last-write-wins.
/// </remarks>
internal sealed class ParameterValueTransfer
{
    private static readonly string[] IdNames = ["ID", "ИД"];
    private static readonly string[] TypeIdNames = ["TypeID", "Type ID", "ИД типа"];

    private readonly ParameterValueConverter _converter = new();

    /// <summary>
    ///     Applies one pair with the full resolution pipeline. A type-bound target is written through
    ///     the same single-pair group path the engine uses, so the behaviour is identical whether a
    ///     pair is processed alone or as part of a batch.
    /// </summary>
    /// <param name="sourceTypeCache">
    ///     When set, the source parameter is read from the element type only through this cache, once
    ///     per type; otherwise it is looked up on the instance first, then on its type.
    /// </param>
    public TransferResultRow ApplyPair(
        Document document,
        TransferPair pair,
        TransferParameter parameter,
        SourceTypeParameterCache? sourceTypeCache = null)
    {
        var typeGroups = new Dictionary<long, TypeWriteGroup>();
        var orderedTypeIds = new List<long>();

        var row = ApplyPairOrDefer(document, pair, parameter, sourceTypeCache, typeGroups, orderedTypeIds);
        if (row is not null) return row;

        var group = typeGroups[orderedTypeIds[0]];
        return ApplyTypeGroup(document, group.Pairs, parameter, sourceTypeCache, group.TypeParameter)[0];
    }

    /// <summary>
    ///     Resolves and applies one pair. When the target parameter is bound to the element type, the
    ///     pair is deferred into <paramref name="typeGroups" /> instead of being written — the type is
    ///     shared, and its value must be decided over the whole group (see
    ///     <see cref="ApplyTypeGroup" />). Returns the result row, or <see langword="null" /> when the
    ///     pair was deferred.
    /// </summary>
    internal TransferResultRow? ApplyPairOrDefer(
        Document document,
        TransferPair pair,
        TransferParameter parameter,
        SourceTypeParameterCache? sourceTypeCache,
        IDictionary<long, TypeWriteGroup> typeGroups,
        ICollection<long> orderedTypeIds)
    {
        var parameterName = parameter.Source.Name;

        // Revit 2022/2023 expose element ids as int32: an id above int32.MaxValue reads as a
        // negative long and GetElement would throw for it. The pair is reported instead of
        // crashing the run.
        if (pair.SourceElementId <= 0 || pair.TargetElementId <= 0)
            return Row(
                pair,
                pair.SourceElementId.ToString(CultureInfo.InvariantCulture),
                pair.TargetElementId.ToString(CultureInfo.InvariantCulture),
                parameterName,
                TransferStatus.Failed,
                "Идентификатор элемента вне диапазона этой версии Revit — перенос для него невозможен.");

        var source = pair.SourceElementId.ToElementId().ToElement<Element>(document);
        var target = pair.TargetElementId.ToElementId().ToElement<Element>(document);

        var sourceName = source?.Name ?? pair.SourceElementId.ToString(CultureInfo.InvariantCulture);
        var targetName = target?.Name ?? pair.TargetElementId.ToString(CultureInfo.InvariantCulture);

        if (source is null)
            return Row(pair, sourceName, targetName, parameterName, TransferStatus.SourceMissing);
        if (target is null)
            return Row(pair, sourceName, targetName, parameterName, TransferStatus.TargetMissing);

        var lookup = ResolveTarget(target, parameter.Target.Name);
        switch (lookup.Kind)
        {
            case TargetLookupKind.Missing:
                return Row(pair, sourceName, targetName, parameterName, TransferStatus.TargetMissing);
            case TargetLookupKind.Instance:
                return ApplyInstancePair(pair, parameter, sourceTypeCache, document, source, target, lookup.Parameter!);
            default:
                if (!typeGroups.TryGetValue(lookup.TypeId, out var group))
                {
                    group = new TypeWriteGroup(lookup.Parameter!);
                    typeGroups[lookup.TypeId] = group;
                    orderedTypeIds.Add(lookup.TypeId);
                }

                group.Pairs.Add(pair);
                return null;
        }
    }

    /// <summary>
    ///     Applies one write for a whole target-type group: the values of all pairs are resolved, and
    ///     a single equal value is written once through the type's canonical parameter. Conflicting
    ///     values fail every row with a reason — the plugin must not pick a winner. Empty sources are
    ///     skipped so they cannot wipe the shared type value.
    /// </summary>
    internal IReadOnlyList<TransferResultRow> ApplyTypeGroup(
        Document document,
        IReadOnlyList<TransferPair> pairs,
        TransferParameter parameter,
        SourceTypeParameterCache? sourceTypeCache,
        Parameter typeParameter)
    {
        var parameterName = parameter.Source.Name;
        var rows = new List<TransferResultRow>(pairs.Count);
        var valued = new List<ValuedPair>(pairs.Count);

        foreach (var pair in pairs)
        {
            var source = pair.SourceElementId.ToElementId().ToElement<Element>(document);
            var target = pair.TargetElementId.ToElementId().ToElement<Element>(document);
            var sourceName = source?.Name ?? pair.SourceElementId.ToString(CultureInfo.InvariantCulture);
            var targetName = target?.Name ?? pair.TargetElementId.ToString(CultureInfo.InvariantCulture);

            if (source is null)
            {
                rows.Add(Row(pair, sourceName, targetName, parameterName, TransferStatus.SourceMissing));
                continue;
            }

            if (target is null)
            {
                rows.Add(Row(pair, sourceName, targetName, parameterName, TransferStatus.TargetMissing));
                continue;
            }

            var sourceValue = ResolveSourceValue(document, source, parameter, sourceTypeCache);
            if (sourceValue.FailureReason is { } failureReason)
            {
                rows.Add(Row(pair, sourceName, targetName, parameterName, TransferStatus.SourceMissing, failureReason));
                continue;
            }

            if (sourceValue.IsMissing)
            {
                rows.Add(Row(pair, sourceName, targetName, parameterName, TransferStatus.SourceMissing));
                continue;
            }

            if (string.IsNullOrEmpty(sourceValue.Value))
            {
                rows.Add(Row(pair, sourceName, targetName, parameterName, TransferStatus.SourceMissing,
                    $"Параметр «{parameter.Source.Name}» пуст — пустое значение в параметр типа не записывается."));
                continue;
            }

            valued.Add(new ValuedPair(pair, sourceName, targetName, sourceValue.Parameter, sourceValue.Value));
        }

        if (valued.Count == 0) return rows;

        // Convert every value first: «2100 мм» and «2.1 м» describe the same value and must not
        // count as a conflict, so distinctness is judged on the converted values.
        var converted = new List<ConvertedPair>(valued.Count);
        foreach (var pair in valued)
        {
            var conversion = _converter.Convert(pair.SourceParameter, typeParameter, pair.Value);
            if (conversion.Kind == WriteKind.Fail)
            {
                rows.Add(Row(pair.Pair, pair.SourceName, pair.TargetName, parameterName,
                    TransferStatus.Failed, conversion.Reason));
                continue;
            }

            converted.Add(new ConvertedPair(pair, conversion));
        }

        if (converted.Count == 0) return rows;

        var distinct = new List<ConvertedPair>();
        foreach (var pair in converted)
        {
            if (distinct.Any(existing => SameConverted(existing.Conversion, pair.Conversion))) continue;
            distinct.Add(pair);
        }

        if (distinct.Count > 1)
        {
            var shown = distinct.Take(3).Select(pair => $"«{pair.Value}»").ToList();
            var valuesText = string.Join(", ", shown);
            if (distinct.Count > 3) valuesText += ", …";
            var conflictReason = $"Тип используется элементами с разными значениями {valuesText} — в параметр типа " +
                                 "можно записать только одно значение. Выровняйте значения или переносите в параметр экземпляра.";
            foreach (var pair in converted)
                rows.Add(Row(pair.Pair, pair.SourceName, pair.TargetName, parameterName, TransferStatus.Failed, conflictReason));
            return rows;
        }

        // Exactly one distinct value: a single write through the type's parameter, and every pair
        // reports the same outcome.
        var single = distinct[0];
        TransferStatus status;
        string? reason = null;
        try
        {
            if (typeParameter.IsReadOnly)
            {
                status = TransferStatus.ReadOnly;
                reason = "Параметр типа только для чтения.";
            }
            else if (IsSameValue(typeParameter, single.Conversion.Value))
            {
                status = TransferStatus.NoChange;
            }
            else if (!WriteValue(typeParameter, single.Conversion))
            {
                status = TransferStatus.Failed;
                reason = single.Conversion.Reason ?? "Значение не подходит под тип параметра.";
            }
            else
            {
                status = IsConverted(single.SourceParameter, typeParameter, single.Conversion)
                    ? TransferStatus.Converted
                    : TransferStatus.Applied;
            }
        }
        catch (Exception exception)
        {
            status = TransferStatus.Failed;
            reason = exception.Message;
        }

        foreach (var pair in converted)
            rows.Add(Row(pair.Pair, pair.SourceName, pair.TargetName, parameterName, status, reason));
        return rows;
    }

    /// <summary>
    ///     Classifies the target parameter of one element: absent, an instance parameter, or a type
    ///     parameter. FindParameter falls back to the element type, and for a type parameter the
    ///     returned handle already belongs to the type element — the canonical handle, the same way
    ///     FilterAssigner distinguishes instance and type targets.
    /// </summary>
    internal TargetLookup ResolveTarget(Element element, string name)
    {
        var parameter = element.FindParameter(name);
        if (parameter is null) return TargetLookup.Missing;

        if (parameter.Element is not { } owner || owner.Id == element.Id)
            return TargetLookup.Instance(parameter);

        return TargetLookup.Type(owner.Id.ToLong(), parameter);
    }

    /// <summary>
    ///     Applies the per-pair write path for an instance-bound target parameter.
    /// </summary>
    private TransferResultRow ApplyInstancePair(
        TransferPair pair,
        TransferParameter parameter,
        SourceTypeParameterCache? sourceTypeCache,
        Document document,
        Element source,
        Element target,
        Parameter targetParameter)
    {
        var parameterName = parameter.Source.Name;

        var sourceValue = ResolveSourceValue(document, source, parameter, sourceTypeCache);
        if (sourceValue.FailureReason is { } failureReason)
            return Row(pair, source.Name, target.Name, parameterName, TransferStatus.SourceMissing, failureReason);
        if (sourceValue.IsMissing)
            return Row(pair, source.Name, target.Name, parameterName, TransferStatus.SourceMissing);

        if (targetParameter.IsReadOnly)
            return Row(pair, source.Name, target.Name, parameterName, TransferStatus.ReadOnly);

        try
        {
            var conversion = _converter.Convert(sourceValue.Parameter, targetParameter, sourceValue.Value);
            if (conversion.Kind == WriteKind.Fail)
                return Row(pair, source.Name, target.Name, parameterName, TransferStatus.Failed, conversion.Reason);

            if (IsSameValue(targetParameter, conversion.Value))
                return Row(pair, source.Name, target.Name, parameterName, TransferStatus.NoChange);

            if (!WriteValue(targetParameter, conversion))
                return Row(
                    pair,
                    source.Name,
                    target.Name,
                    parameterName,
                    TransferStatus.Failed,
                    conversion.Reason ?? "Значение не подходит под тип параметра.");

            var status = IsConverted(sourceValue.Parameter, targetParameter, conversion)
                ? TransferStatus.Converted
                : TransferStatus.Applied;
            return Row(pair, source.Name, target.Name, parameterName, status);
        }
        catch (Exception exception)
        {
            return Row(pair, source.Name, target.Name, parameterName, TransferStatus.Failed, exception.Message);
        }
    }

    /// <summary>
    ///     Resolves the source value of one pair: a pseudo-source, the cached type value, or the
    ///     parameter on the element (with a fallback to its type). Returns the failure reason when
    ///     there is no value; the caller builds the row with the pair's names.
    /// </summary>
    private static SourceValue ResolveSourceValue(
        Document document,
        Element source,
        TransferParameter parameter,
        SourceTypeParameterCache? sourceTypeCache)
    {
        var pseudoValue = TryGetPseudoSourceValue(source, parameter.Source.Name);
        if (pseudoValue is not null)
            return new SourceValue(null, pseudoValue, null);

        if (sourceTypeCache is not null)
        {
            var sourceTypeValue = sourceTypeCache.Get(source, parameter.Source.Name);
            if (sourceTypeValue is null)
            {
                // «Read from type» was ticked, but the value lives on the instance: name the actual
                // cause instead of the bare «source is missing» status.
                var reason = source.FindParameter(parameter.Source.Name) is null
                    ? null
                    : $"Параметр «{parameter.Source.Name}» есть на экземпляре, но не на типе — " +
                      "снимите галочку «Читать с типа» у источника.";
                return new SourceValue(null, string.Empty, reason, isMissing: true);
            }

            return new SourceValue(sourceTypeValue.Value.Parameter, sourceTypeValue.Value.Value, null);
        }

        var sourceParameter = FindParameterOnElementOrType(document, source, parameter.Source.Name);
        if (sourceParameter is null)
            return new SourceValue(null, string.Empty, null, isMissing: true);

        return new SourceValue(sourceParameter, FormatValue(sourceParameter), null);
    }

    private static TransferResultRow Row(
        TransferPair pair,
        string sourceName,
        string targetName,
        string parameterName,
        TransferStatus status,
        string? reason = null) =>
        new(
            pair.SourceElementId,
            sourceName,
            pair.TargetElementId,
            targetName,
            parameterName,
            status,
            reason);

    /// <summary>
    ///     The pseudo-sources «ID» and «TypeID» (Russian and English) expose the element's ids as
    ///     text, so a transfer copies them like a regular string parameter. They are resolved before
    ///     the parameter lookup, which would never find them on the element.
    /// </summary>
    private static string? TryGetPseudoSourceValue(Element source, string name)
    {
        if (MatchesAny(name, IdNames))
            return source.Id.ToLong().ToString(CultureInfo.InvariantCulture);

        if (!MatchesAny(name, TypeIdNames)) return null;

        var typeId = source.GetTypeId();
        return typeId == ElementId.InvalidElementId
            ? null
            : typeId.ToLong().ToString(CultureInfo.InvariantCulture);
    }

    private static bool MatchesAny(string name, string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Finds a parameter by display name on the element, then on its element type: family type
    ///     parameters (e.g. «Код по классификатору») live on the type, not on the instance.
    /// </summary>
    private static Parameter? FindParameterOnElementOrType(Document document, Element element, string name)
    {
        var parameter = element.FindParameter(name);
        if (parameter is not null) return parameter;

        var typeId = element.GetTypeId();
        if (typeId == ElementId.InvalidElementId) return null;

        return typeId.ToElement<Element>(document)?.FindParameter(name);
    }

    /// <summary>
    ///     The typed no-change check: the target already holds the converted value. Strings compare
    ///     ordinally, integers and ids exactly, doubles within a relative epsilon; an unset target
    ///     never counts as equal.
    /// </summary>
    private static bool IsSameValue(Parameter target, object? value)
    {
        switch (value)
        {
            case string text:
                return target.HasValue
                       && string.Equals(target.AsString() ?? string.Empty, text, StringComparison.Ordinal);
            case int integer:
                return target.HasValue && target.AsInteger() == integer;
            case double number:
                return target.HasValue && IsAlmostEqual(target.AsDouble(), number);
            case ElementId id:
                return target.HasValue && target.AsElementId() == id;
            default:
                return false;
        }
    }

    /// <summary>
    ///     Two conversion results describe the same value when their kinds match and the converted
    ///     values are equal: strings ordinally, doubles within the shared epsilon.
    /// </summary>
    private static bool SameConverted(ConversionResult left, ConversionResult right)
    {
        if (left.Kind != right.Kind) return false;
        return ValuesEqual(left.Value, right.Value);
    }

    private static bool ValuesEqual(object? left, object? right)
    {
        return (left, right) switch
        {
            (string l, string r) => string.Equals(l, r, StringComparison.Ordinal),
            (int l, int r) => l == r,
            (double l, double r) => IsAlmostEqual(l, r),
            (ElementId l, ElementId r) => l == r,
            _ => Equals(left, right)
        };
    }

    private static bool IsAlmostEqual(double left, double right)
    {
        var tolerance = 1e-9 * Math.Max(Math.Abs(left), Math.Abs(right));
        return Math.Abs(left - right) <= tolerance;
    }

    /// <summary>
    ///     Applies the conversion result: a typed <c>Set</c>, or <c>SetValueString</c> with the
    ///     normalized text.
    /// </summary>
    private static bool WriteValue(Parameter target, ConversionResult conversion)
    {
        switch (conversion.Kind)
        {
            case WriteKind.TypedValue:
                return conversion.Value switch
                {
                    string text => target.Set(text),
                    int integer => target.Set(integer),
                    double number => target.Set(number),
                    ElementId id => target.Set(id),
                    _ => false
                };
            case WriteKind.SetValueString:
                return conversion.Value is string normalizedText && target.SetValueString(normalizedText);
            default:
                return false;
        }
    }

    /// <summary>
    ///     The write counts as converted when the stored form changed: the source text was parsed
    ///     into a number, the storage types were crossed, or the converter rescaled a numeric value
    ///     across the measured/bare-number boundary.
    /// </summary>
    private static bool IsConverted(Parameter? source, Parameter target, ConversionResult conversion)
    {
        if (conversion.Kind == WriteKind.SetValueString) return true;
        if (source is null) return StorageType.String != target.StorageType;
        return source.StorageType != target.StorageType || conversion.Rescaled;
    }

    internal static string FormatValue(Parameter parameter)
    {
        try
        {
            return parameter.HasValue ? parameter.AsValueString() ?? string.Empty : string.Empty;
        }
        catch
        {
            return parameter.AsString() ?? string.Empty;
        }
    }

    /// <summary>
    ///     The resolved source value of one pair, or the reason there is none. An absent reason with
    ///     <see cref="IsMissing" /> means the element lacks the source parameter entirely; an absent
    ///     reason with a present value means the parameter exists but is empty.
    /// </summary>
    private readonly struct SourceValue
    {
        public SourceValue(Parameter? parameter, string value, string? failureReason, bool isMissing = false)
        {
            Parameter = parameter;
            Value = value;
            FailureReason = failureReason;
            IsMissing = isMissing;
        }

        public Parameter? Parameter { get; }

        public string Value { get; }

        public string? FailureReason { get; }

        /// <summary>Whether the source element has no source parameter at all.</summary>
        public bool IsMissing { get; }
    }

    /// <summary>A pair whose source value was resolved successfully.</summary>
    private readonly struct ValuedPair
    {
        public ValuedPair(TransferPair pair, string sourceName, string targetName, Parameter? sourceParameter, string value)
        {
            Pair = pair;
            SourceName = sourceName;
            TargetName = targetName;
            SourceParameter = sourceParameter;
            Value = value;
        }

        public TransferPair Pair { get; }

        public string SourceName { get; }

        public string TargetName { get; }

        public Parameter? SourceParameter { get; }

        public string Value { get; }
    }

    /// <summary>A valued pair whose value converted into the target's storage type.</summary>
    private readonly struct ConvertedPair
    {
        public ConvertedPair(ValuedPair pair, ConversionResult conversion)
        {
            Pair = pair.Pair;
            SourceName = pair.SourceName;
            TargetName = pair.TargetName;
            SourceParameter = pair.SourceParameter;
            Value = pair.Value;
            Conversion = conversion;
        }

        public TransferPair Pair { get; }

        public string SourceName { get; }

        public string TargetName { get; }

        public Parameter? SourceParameter { get; }

        public string Value { get; }

        public ConversionResult Conversion { get; }
    }
}
