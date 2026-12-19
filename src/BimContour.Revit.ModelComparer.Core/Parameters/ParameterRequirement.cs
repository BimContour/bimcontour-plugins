using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ModelComparer.Core.Parameters;

/// <summary>
///     The required parameters of one classifier code: the table fields whose checkbox is active in
///     at least one row of the code, except the parameters Revit computes.
/// </summary>
public sealed class ParameterRequirement
{
    /// <summary>Creates the requirement of one code.</summary>
    /// <param name="code">The classifier code.</param>
    /// <param name="description">The first non-empty «Описание по классификатору» of the code; empty when none.</param>
    /// <param name="parameters">The parameter names in the order of their first appearance in the table.</param>
    /// <exception cref="ArgumentNullException">The code or the parameter list is <see langword="null" />.</exception>
    public ParameterRequirement(string code, string description, IReadOnlyList<string> parameters)
    {
        Code = code ?? throw new ArgumentNullException(nameof(code));
        Description = description ?? string.Empty;
        Parameters = parameters?.ToArray() ?? throw new ArgumentNullException(nameof(parameters));
    }

    /// <summary>The classifier code.</summary>
    public string Code { get; }

    /// <summary>The first non-empty «Описание по классификатору» of the code; empty when none.</summary>
    public string Description { get; }

    /// <summary>The required parameter names in the order of their first appearance in the table.</summary>
    public IReadOnlyList<string> Parameters { get; }
}
