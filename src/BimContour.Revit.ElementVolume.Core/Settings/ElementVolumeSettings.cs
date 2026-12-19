using System;
using BimContour.Revit.ElementVolume.Core.Materials;

namespace BimContour.Revit.ElementVolume.Core.Settings;

/// <summary>Why the settings form cannot be applied.</summary>
public enum ElementVolumeSettingsError
{
    /// <summary>The settings are complete.</summary>
    None,

    /// <summary>The parameter name is empty — the run would have nothing to look up or create.</summary>
    EmptyParameterName
}

/// <summary>
///     The plugin settings of the volume run: the categories, the parameter to fill, whether a
///     missing project parameter is created and the material exclusions. The defaults describe the
///     reference model: the «Лестницы» and «Пандусы» categories, the «Объем» parameter of the Volume
///     type and the finishing materials to leave out.
/// </summary>
public sealed class ElementVolumeSettings
{
    /// <summary>The default parameter name.</summary>
    public const string DefaultParameterName = "Объем";

    /// <summary>
    ///     The default exclusion patterns: the finishing materials of the reference model. The list
    ///     is user-editable, so it stays a plain string in the settings.
    /// </summary>
    public const string DefaultExcludedMaterials = "Керамогранит; Отделоч; Отделка; Плитка; Штукатурка; Краска; Обои";

    /// <summary>Whether a missing project parameter is created by default.</summary>
    public const bool DefaultCreateProjectParameter = true;

    /// <summary>
    ///     Creates the settings.
    /// </summary>
    /// <param name="parameterName">The instance parameter to fill.</param>
    /// <param name="excludedMaterials">The exclusion substrings, separated by semicolons and/or commas.</param>
    /// <param name="createProjectParameter">Whether a missing project parameter is created and bound.</param>
    public ElementVolumeSettings(
        string parameterName,
        string excludedMaterials,
        bool createProjectParameter)
    {
        ParameterName = parameterName ?? string.Empty;
        ExcludedMaterials = excludedMaterials ?? string.Empty;
        CreateProjectParameter = createProjectParameter;
    }

    /// <summary>The instance parameter the volume is written to.</summary>
    public string ParameterName { get; }

    /// <summary>The material-name substrings that keep a material out of the volume.</summary>
    public string ExcludedMaterials { get; }

    /// <summary>Whether a missing project parameter is created and bound to the selected categories.</summary>
    public bool CreateProjectParameter { get; }

    /// <summary>The trimmed parameter name; the name the run looks up and creates.</summary>
    public string EffectiveParameterName => ParameterName.Trim();

    /// <summary>
    ///     Validates the settings the run needs. The category selection is validated by the view
    ///     model, because it depends on the document catalog rather than on the settings text.
    /// </summary>
    public ElementVolumeSettingsError Validate()
        => string.IsNullOrWhiteSpace(ParameterName)
            ? ElementVolumeSettingsError.EmptyParameterName
            : ElementVolumeSettingsError.None;

    /// <summary>Builds the exclusion filter from <see cref="ExcludedMaterials" />.</summary>
    public MaterialNameFilter CreateMaterialFilter() => MaterialNameFilter.Parse(ExcludedMaterials);
}
