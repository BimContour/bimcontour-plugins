using System;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     The validation result of one element: the identifying fields of the report table, the status
///     and the found problems.
/// </summary>
public sealed class ElementRecord
{
    /// <summary>
    ///     Creates the record. The validation engine is the only producer in normal use.
    /// </summary>
    public ElementRecord(
        string uniqueId,
        long elementId,
        string name,
        string familyName,
        string typeName,
        string categoryName,
        string? code,
        ValidationStatus status,
        IReadOnlyList<string> missingParameters,
        IReadOnlyList<InvalidValue> invalidValues)
    {
        UniqueId = uniqueId ?? throw new ArgumentNullException(nameof(uniqueId));
        ElementId = elementId;
        Name = name ?? string.Empty;
        FamilyName = familyName ?? string.Empty;
        TypeName = typeName ?? string.Empty;
        CategoryName = categoryName ?? string.Empty;
        Code = code;
        Status = status;
        MissingParameters = missingParameters ?? throw new ArgumentNullException(nameof(missingParameters));
        InvalidValues = invalidValues ?? throw new ArgumentNullException(nameof(invalidValues));
    }

    /// <summary>The Revit unique id.</summary>
    public string UniqueId { get; }

    /// <summary>The Revit element id.</summary>
    public long ElementId { get; }

    /// <summary>The element name.</summary>
    public string Name { get; }

    /// <summary>The family name; empty for non-family elements.</summary>
    public string FamilyName { get; }

    /// <summary>The type name.</summary>
    public string TypeName { get; }

    /// <summary>The display name of the element category.</summary>
    public string CategoryName { get; }

    /// <summary>The trimmed code value; <see langword="null" /> when empty or absent.</summary>
    public string? Code { get; }

    /// <summary>The validation outcome.</summary>
    public ValidationStatus Status { get; }

    /// <summary>
    ///     The required parameters left empty, sorted by name. Filled when the status is
    ///     <see cref="ValidationStatus.MissingRequired" />.
    /// </summary>
    public IReadOnlyList<string> MissingParameters { get; }

    /// <summary>
    ///     The filled parameters holding a value outside the classifier table list, sorted by name. Filled for
    ///     both <see cref="ValidationStatus.MissingRequired" /> and
    ///     <see cref="ValidationStatus.InvalidValue" />.
    /// </summary>
    public IReadOnlyList<InvalidValue> InvalidValues { get; }
}
