using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BimContour.Revit.ElementLength.Core.Definitions;
using BimContour.Revit.ElementLength.Core.Sections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.ElementLength.ViewModels;

/// <summary>
///     One row of the «Группы» table: the section group with its display texts, the editable
///     density input (drives the calculated mass and the group's total mass) and the editable mass
///     input. The texts update the underlying group, so the «Записать» command reads the live
///     values straight from the rows.
/// </summary>
public sealed partial class SectionGroupRowViewModel : ObservableObject
{
    private const int RepresentativeLimit = 3;

    public SectionGroupRowViewModel(
        SectionGroup group,
        IReadOnlyDictionary<long, string> typeNamesByElementId,
        IReadOnlyDictionary<string, GroupMassAssignment>? previousAssignments)
    {
        Group = group ?? throw new ArgumentNullException(nameof(group));
        SectionText = group.WidthMm.ToString("F0", CultureInfo.InvariantCulture)
                      + " × " + group.HeightMm.ToString("F0", CultureInfo.InvariantCulture);
        AreaText = group.AreaMm2.ToString("N0", CultureInfo.InvariantCulture);
        CountText = group.Count.ToString(CultureInfo.InvariantCulture);
        FamiliesText = BuildFamilies(group, typeNamesByElementId);

        if (previousAssignments is not null && previousAssignments.TryGetValue(group.Key.ToString(), out var stored))
        {
            ApplyStored(stored);
        }
        else
        {
            _densityText = group.DensityKgPerCubicMeter.ToString("0.###", CultureInfo.InvariantCulture);
            _massText = group.MassPerMeterValue.HasValue ? FormatMass(group.MassPerMeterValue.Value) : string.Empty;
        }

        RefreshMassTexts();
    }

    /// <summary>The underlying group: the section data and the member element ids.</summary>
    public SectionGroup Group { get; }

    /// <summary>The section sizes as «W × H», in millimeters.</summary>
    public string SectionText { get; }

    /// <summary>The mean section area in mm².</summary>
    public string AreaText { get; }

    public string CountText { get; }

    /// <summary>The member type names, up to three plus «+N».</summary>
    public string FamiliesText { get; }

    /// <summary>
    ///     The editable density in kg/m³. An empty or invalid input falls back to the default steel
    ///     density — the group always has a density to compute its masses with.
    /// </summary>
    [ObservableProperty] private string _densityText = string.Empty;

    partial void OnDensityTextChanged(string value)
    {
        Group.DensityKgPerCubicMeter = TryParsePositiveNumber(value, out var density)
            ? density
            : SectionGroup.SteelDensityKgPerCubicMeter;
        RefreshMassTexts();
    }

    /// <summary>The reference mass of one running meter, kg/m — area × density.</summary>
    [ObservableProperty] private string _calculatedMassText = string.Empty;

    /// <summary>The mass of the group's elements by running meter, t — «Масса п.м.» × Σ lengths.</summary>
    [ObservableProperty] private string _massByLengthText = string.Empty;

    /// <summary>The mass of the group's elements by density, t — Σ volume × density.</summary>
    [ObservableProperty] private string _massByDensityText = string.Empty;

    /// <summary>The editable mass input in kg per running meter; empty clears the group's value.</summary>
    [ObservableProperty] private string _massText = string.Empty;

    partial void OnMassTextChanged(string value)
    {
        Group.MassPerMeterValue = TryParsePositiveNumber(value, out var mass) ? mass : null;
        RefreshMassTexts();
    }

    /// <summary>The «Проверка» column text; empty when the group has no suspicious values.</summary>
    [ObservableProperty] private string _healthText = string.Empty;

    /// <summary>The «Проверка» column tooltip with the concrete numbers of the flag.</summary>
    [ObservableProperty] private string _healthToolTip = string.Empty;

    /// <summary>Whether the group is flagged by the health check — drives the warning color.</summary>
    [ObservableProperty] private bool _hasHealthIssue;

    /// <summary>Restores the stored density and mass into the editable inputs.</summary>
    public void ApplyStored(GroupMassAssignment assignment)
    {
        DensityText = assignment.DensityKgPerCubicMeter.ToString("0.###", CultureInfo.InvariantCulture);
        MassText = FormatMass(assignment.MassPerMeterKg);
    }

    /// <summary>Applies the health-check verdict of the group to the row display.</summary>
    public void ApplyHealth(SectionHealthResult result)
    {
        HasHealthIssue = result.Status != SectionHealthStatus.Ok;

        switch (result.Status)
        {
            case SectionHealthStatus.Ok:
                HealthText = string.Empty;
                HealthToolTip = string.Empty;
                break;

            case SectionHealthStatus.SuspiciousAssignedMass:
                HealthText = "Подозрительная масса";
                HealthToolTip = "Введённая масса п.м. " + DescribeRatio(result.DeviationRatio)
                                + " расчётной (площадь × плотность). Проверьте значение и единицы.";
                break;

            case SectionHealthStatus.MassTotalsMismatch:
                HealthText = "Массы расходятся";
                HealthToolTip = "Масса по п.м. и масса по плотности расходятся в "
                                + result.DeviationRatio.ToString("0.##", CultureInfo.InvariantCulture)
                                + " раза — сечение группы не согласовано с геометрией элементов.";
                break;

            case SectionHealthStatus.AtypicalCalculatedMass:
                HealthText = "Нетипичное сечение";
                HealthToolTip = double.IsInfinity(result.ZScore)
                    ? "Расчётная масса п.м. " + DescribeRatio(result.DeviationRatio)
                      + " типичной по модели — возможна ошибка группировки или другой материал."
                    : "Расчётная масса п.м. далека от типичной по модели (z = "
                      + result.ZScore.ToString("0.#", CultureInfo.InvariantCulture)
                      + ") — возможна ошибка группировки или другой материал.";
                break;
        }
    }

    private static string DescribeRatio(double ratio) =>
        ratio >= 1.0
            ? "в " + ratio.ToString("0.##", CultureInfo.InvariantCulture) + " раза выше"
            : "в " + (1.0 / ratio).ToString("0.##", CultureInfo.InvariantCulture) + " раза ниже";

    /// <summary>
    ///     Fills the input with the calculated reference mass when it is empty — the user only
    ///     decides which rows to keep filled. A value already entered by hand is left untouched.
    /// </summary>
    public void FillWithCalculatedMass()
    {
        if (!string.IsNullOrWhiteSpace(MassText)) return;

        MassText = FormatMass(Group.CalculatedMassPerMeterKg);
    }

    /// <summary>Recomputes the display texts that depend on the density and the assigned mass.</summary>
    private void RefreshMassTexts()
    {
        CalculatedMassText = Group.CalculatedMassPerMeterKg.ToString("0.0##", CultureInfo.InvariantCulture);
        MassByLengthText = (Group.MassByLengthKg / 1000.0).ToString("N2", CultureInfo.InvariantCulture);
        MassByDensityText = (Group.TotalMassKg / 1000.0).ToString("N2", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     Parses a positive number: a comma or dot decimal separator and optional thousand
    ///     separators («1 234,5»). Empty or invalid text returns <see langword="false" />.
    /// </summary>
    public static bool TryParsePositiveNumber(string? text, out double value)
    {
        value = 0.0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        // Whitespace — regular, non-breaking and thin — is stripped first, so a thousand
        // separator is never mistaken for a decimal one; only then the comma becomes a dot.
        var normalized = text!
            .Replace(" ", string.Empty)
            .Replace(" ", string.Empty)
            .Replace(" ", string.Empty)
            .Replace(" ", string.Empty)
            .Replace(',', '.');

        if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            return false;

        if (value <= 0.0 || double.IsNaN(value) || double.IsInfinity(value)) return false;

        return true;
    }

    private static string FormatMass(double value) => value.ToString("0.0###", CultureInfo.InvariantCulture);

    private static string BuildFamilies(SectionGroup group, IReadOnlyDictionary<long, string> typeNamesByElementId)
    {
        var representatives = new List<string>();
        foreach (var id in group.ElementIds)
        {
            if (!typeNamesByElementId.TryGetValue(id, out var typeName) || string.IsNullOrWhiteSpace(typeName)) continue;
            if (representatives.Contains(typeName, StringComparer.OrdinalIgnoreCase)) continue;

            representatives.Add(typeName);
            if (representatives.Count == RepresentativeLimit) break;
        }

        var remaining = group.Count - representatives.Count;
        var text = string.Join(", ", representatives);
        if (remaining > 0)
            text += " +" + remaining.ToString(CultureInfo.InvariantCulture);

        return text;
    }
}
