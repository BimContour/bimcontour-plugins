using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>
///     The parsed semantic model of a report («Семантическая модель отчёта», format
///     <c>bimcontour/report-model</c> v1): the report identity, its positions, the root parameter
///     lists and the non-blocking reading/validation warnings.
/// </summary>
public sealed class ReportModel
{
    private static readonly IReadOnlyList<ReportPosition> NoPositions = Array.Empty<ReportPosition>();
    private static readonly IReadOnlyList<string> NoNames = Array.Empty<string>();

    /// <summary>Creates a model.</summary>
    public ReportModel(
        int reportId,
        string reportName,
        DateTimeOffset? generatedAt,
        IReadOnlyList<ReportPosition>? positions,
        IReadOnlyList<string>? parameterNames,
        IReadOnlyList<string>? classificationParameterNames,
        IReadOnlyList<string>? notes,
        IReadOnlyList<string>? warnings)
    {
        ReportId = reportId;
        ReportName = string.IsNullOrWhiteSpace(reportName) ? "Семантическая модель отчёта" : reportName;
        GeneratedAt = generatedAt;
        Positions = positions ?? NoPositions;
        ParameterNames = parameterNames ?? NoNames;
        ClassificationParameterNames = classificationParameterNames ?? NoNames;
        Notes = notes ?? NoNames;
        Warnings = warnings ?? NoNames;
        EnabledPositions = Positions.Where(position => position.Enabled).ToList();
    }

    /// <summary>The report id from the BI tool.</summary>
    public int ReportId { get; }

    /// <summary>The report name («Бюджетный отчёт»).</summary>
    public string ReportName { get; }

    /// <summary>When the model was exported.</summary>
    public DateTimeOffset? GeneratedAt { get; }

    /// <summary>All positions in export order.</summary>
    public IReadOnlyList<ReportPosition> Positions { get; }

    /// <summary>The parameter names declared by the report.</summary>
    public IReadOnlyList<string> ParameterNames { get; }

    /// <summary>The classifier description parameter names of the report.</summary>
    public IReadOnlyList<string> ClassificationParameterNames { get; }

    /// <summary>Report-level notes (for example the rooms explanation).</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>Non-blocking reading and domain warnings.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The enabled positions; only they produce schedules and check views.</summary>
    public IReadOnlyList<ReportPosition> EnabledPositions { get; }

    /// <summary>Whether the model has any position at all.</summary>
    public bool IsEmpty => Positions.Count == 0;

    /// <summary>Finds a position by its code (ordinal comparison); null when absent.</summary>
    public ReportPosition? FindPosition(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;

        var key = code!.Trim();
        return Positions.FirstOrDefault(position =>
            string.Equals(position.Code, key, StringComparison.Ordinal));
    }
}
