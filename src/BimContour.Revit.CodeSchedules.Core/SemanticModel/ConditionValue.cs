using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>The JSON value kind of a classification condition's right-hand side.</summary>
public enum ConditionValueKind
{
    /// <summary>The value is absent.</summary>
    Null,

    /// <summary>A text value.</summary>
    String,

    /// <summary>A numeric value.</summary>
    Number,

    /// <summary>A boolean value.</summary>
    Boolean,

    /// <summary>A list of values (the <c>in</c> operator).</summary>
    Array,

    /// <summary>An object the plugin does not understand; kept as raw text.</summary>
    Object
}

/// <summary>
///     The right-hand side of a classification condition: a string, a number, a boolean, a list
///     (for <c>in</c>) or an absent value. Keeping the JSON type matters because the report model
///     compares <c>Demo_Подземная часть</c> to the number <c>1</c>, not to the string <c>"1"</c>.
/// </summary>
public sealed class ConditionValue
{
    private static readonly IReadOnlyList<ConditionValue> NoItems = Array.Empty<ConditionValue>();

    private ConditionValue(
        ConditionValueKind kind,
        string? text,
        double? number,
        bool? boolean,
        IReadOnlyList<ConditionValue>? items)
    {
        Kind = kind;
        Text = text;
        Number = number;
        Boolean = boolean;
        Items = items ?? NoItems;
    }

    /// <summary>The value kind.</summary>
    public ConditionValueKind Kind { get; }

    /// <summary>The text of a string value; otherwise <see langword="null" />.</summary>
    public string? Text { get; }

    /// <summary>The numeric value; otherwise <see langword="null" />.</summary>
    public double? Number { get; }

    /// <summary>The boolean value; otherwise <see langword="null" />.</summary>
    public bool? Boolean { get; }

    /// <summary>The items of an array value; empty for the other kinds.</summary>
    public IReadOnlyList<ConditionValue> Items { get; }

    /// <summary>Whether the value carries no usable value (absent, empty text, empty list).</summary>
    public bool IsEmpty => Kind switch
    {
        ConditionValueKind.Null => true,
        ConditionValueKind.String => string.IsNullOrWhiteSpace(Text),
        ConditionValueKind.Array => Items.Count == 0,
        _ => false
    };

    /// <summary>A human-readable representation for condition descriptions.</summary>
    public string DisplayText => Kind switch
    {
        ConditionValueKind.Null => "—",
        ConditionValueKind.String => "«" + (Text ?? string.Empty) + "»",
        ConditionValueKind.Number => (Number ?? 0d).ToString("0.################", CultureInfo.InvariantCulture),
        ConditionValueKind.Boolean => Boolean == true ? "да" : "нет",
        ConditionValueKind.Array => "[" + string.Join(", ", Items.Select(item => item.DisplayText)) + "]",
        _ => Text ?? string.Empty
    };

    /// <summary>Creates a text value.</summary>
    public static ConditionValue FromString(string? value) =>
        new(ConditionValueKind.String, value ?? string.Empty, null, null, null);

    /// <summary>Creates a numeric value.</summary>
    public static ConditionValue FromNumber(double value) =>
        new(ConditionValueKind.Number, null, value, null, null);

    /// <summary>Creates a boolean value.</summary>
    public static ConditionValue FromBoolean(bool value) =>
        new(ConditionValueKind.Boolean, null, null, value, null);

    /// <summary>Creates an empty (absent) value.</summary>
    public static ConditionValue None { get; } = new(ConditionValueKind.Null, null, null, null, null);

    /// <summary>Creates an array value from text items (the <c>in</c> operator).</summary>
    public static ConditionValue FromStrings(IEnumerable<string> values)
    {
        if (values is null) throw new ArgumentNullException(nameof(values));
        return new ConditionValue(
            ConditionValueKind.Array,
            null,
            null,
            null,
            values.Select(FromString).ToList());
    }

    /// <summary>
    ///     Converts a JSON value into the condition value. Unknown object shapes are kept as raw
    ///     text so a future model field cannot crash the reader.
    /// </summary>
    public static ConditionValue FromJson(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                return FromString(element.GetString());

            case JsonValueKind.Number:
                return element.TryGetDouble(out var number)
                    ? FromNumber(number)
                    : FromString(element.GetRawText());

            case JsonValueKind.True:
                return FromBoolean(true);

            case JsonValueKind.False:
                return FromBoolean(false);

            case JsonValueKind.Array:
                {
                    var items = new List<ConditionValue>();
                    foreach (var item in element.EnumerateArray())
                        items.Add(FromJson(item));
                    return new ConditionValue(ConditionValueKind.Array, null, null, null, items);
                }

            case JsonValueKind.Object:
                return new ConditionValue(ConditionValueKind.Object, element.GetRawText(), null, null, null);

            default:
                return None;
        }
    }
}
