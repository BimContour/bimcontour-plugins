using System;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>
///     The kind of an element property a classification condition refers to.
/// </summary>
public enum FieldReferenceKind
{
    /// <summary>The field path is not recognized; the condition cannot be evaluated.</summary>
    Unknown,

    /// <summary>An instance parameter of the element («Pars.Demo_Описание»).</summary>
    InstanceParameter,

    /// <summary>A parameter of the element's type («Pars.Тип.Pars['Описание по классификатору']»).</summary>
    TypeParameter,

    /// <summary>The element's Revit category («Category»).</summary>
    Category,

    /// <summary>The element's name, which for instances is the type name («Name»).</summary>
    ElementName,

    /// <summary>A bounding-box coordinate («Boundings.Bottom»).</summary>
    Bounding,

    /// <summary>A material quantity («Materials.0.Volume»).</summary>
    Material
}

/// <summary>
///     A parsed semantic-model field path, e.g. <c>Pars.Тип.Pars['Описание по классификатору']</c>.
///     The report model stores fields as Tangl paths; the plugin needs to know whether to read an
///     instance parameter, a type parameter, the category, the name, a bounding-box side or a
///     material quantity.
/// </summary>
public sealed class FieldReference
{
    private const string InstancePrefix = "Pars";
    private const string TypePrefix = "Pars.Тип.Pars";

    private FieldReference(string raw, FieldReferenceKind kind, string? parameterName)
    {
        Raw = raw;
        Kind = kind;
        ParameterName = parameterName;
    }

    /// <summary>The original field path from the report model.</summary>
    public string Raw { get; }

    /// <summary>The kind of the element property.</summary>
    public FieldReferenceKind Kind { get; }

    /// <summary>
    ///     The parameter name for parameter fields, the bounding-box side for a bounding field, or
    ///     the raw material path for a material field; otherwise <see langword="null" />.
    /// </summary>
    public string? ParameterName { get; }

    /// <summary>Whether the field path was parsed into a supported reference.</summary>
    public bool IsKnown => Kind != FieldReferenceKind.Unknown;

    /// <summary>A human-readable name for the condition text.</summary>
    public string DisplayName => Kind switch
    {
        FieldReferenceKind.InstanceParameter => ParameterName ?? Raw,
        FieldReferenceKind.TypeParameter => "Тип: " + (ParameterName ?? Raw),
        FieldReferenceKind.Category => "Категория",
        FieldReferenceKind.ElementName => "Имя",
        FieldReferenceKind.Bounding => "Границы: " + BoundingSideText(ParameterName),
        FieldReferenceKind.Material => "Материал: " + Raw,
        _ => Raw
    };

    /// <summary>
    ///     Parses a field path. An unrecognized path is returned as
    ///     <see cref="FieldReferenceKind.Unknown" /> instead of throwing: the model reader keeps the
    ///     position and reports a warning, so one unknown field cannot block the whole model.
    /// </summary>
    public static FieldReference Parse(string? raw)
    {
        var field = (raw ?? string.Empty).Trim();
        if (field.Length == 0) return new FieldReference(field, FieldReferenceKind.Unknown, null);

        // The Tangl path is «Pars.Тип.Pars['Имя']» or «Pars.Тип.Pars.Имя»; the type prefix must be
        // checked first because the instance prefix «Pars» is its start too.
        if (field.StartsWith(TypePrefix, StringComparison.Ordinal) && IsBoundary(field, TypePrefix.Length))
        {
            var parameter = ParameterNameAfter(field, TypePrefix.Length);
            return parameter is null
                ? new FieldReference(field, FieldReferenceKind.Unknown, null)
                : new FieldReference(field, FieldReferenceKind.TypeParameter, parameter);
        }

        if (field.StartsWith(InstancePrefix, StringComparison.Ordinal) && IsBoundary(field, InstancePrefix.Length))
        {
            var parameter = ParameterNameAfter(field, InstancePrefix.Length);
            return parameter is null
                ? new FieldReference(field, FieldReferenceKind.Unknown, null)
                : new FieldReference(field, FieldReferenceKind.InstanceParameter, parameter);
        }

        if (string.Equals(field, "Category", StringComparison.OrdinalIgnoreCase))
            return new FieldReference(field, FieldReferenceKind.Category, null);

        if (string.Equals(field, "Name", StringComparison.OrdinalIgnoreCase))
            return new FieldReference(field, FieldReferenceKind.ElementName, null);

        if (field.StartsWith("Boundings.", StringComparison.OrdinalIgnoreCase))
        {
            var side = field.Substring("Boundings.".Length).Trim();
            return new FieldReference(field, FieldReferenceKind.Bounding, side);
        }

        if (field.StartsWith("Materials.", StringComparison.OrdinalIgnoreCase))
            return new FieldReference(field, FieldReferenceKind.Material, field);

        return new FieldReference(field, FieldReferenceKind.Unknown, null);
    }

    /// <summary>
    ///     Whether the prefix is followed by a path separator, so «Pars.Тип.ParsSomething» is not
    ///     mistaken for a type-parameter path.
    /// </summary>
    private static bool IsBoundary(string field, int index) =>
        index >= field.Length || field[index] is '.' or '[';

    /// <summary>
    ///     Extracts the parameter name after the prefix. Both <c>Pars.X</c> and <c>Pars['X']</c>
    ///     forms are accepted; a nested path (<c>Pars.Профиль.Pars.X</c>) is not a parameter the
    ///     plugin can read and returns <see langword="null" />.
    /// </summary>
    private static string? ParameterNameAfter(string field, int prefixLength)
    {
        var rest = field.Substring(prefixLength).Trim();
        if (rest.StartsWith(".", StringComparison.Ordinal))
            rest = rest.Substring(1).Trim();

        if (rest.Length == 0) return null;

        if (rest.StartsWith("[", StringComparison.Ordinal))
        {
            if (!rest.EndsWith("]", StringComparison.Ordinal) || rest.Length < 3) return null;

            var name = rest.Substring(1, rest.Length - 2).Trim();
            name = name.Trim('\'', '"');
            return name.Length == 0 ? null : name;
        }

        return rest.IndexOf(".", StringComparison.Ordinal) >= 0 ? null : rest;
    }

    private static string BoundingSideText(string? side) => side switch
    {
        "Bottom" => "низ",
        "Top" => "верх",
        "Left" => "лево",
        "Right" => "право",
        _ => side ?? "?"
    };
}
