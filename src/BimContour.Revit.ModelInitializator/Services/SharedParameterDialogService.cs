using System.Collections.Generic;
using BimContour.Revit.ModelInitializator.Views;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Asks the user for a shared parameter's name, data type and description, or returns
///     <see langword="null"/> when the dialog is dismissed.
/// </summary>
public sealed class SharedParameterDialogService
{
    /// <summary>
    ///     Prompts for a shared parameter, pre-filled with <paramref name="initial"/> when editing.
    /// </summary>
    public SharedParameterInput? Prompt(IReadOnlyList<string> dataTypes, SharedParameterInput? initial = null)
    {
        var dialog = new SharedParameterDialog(
            dataTypes,
            initial?.Name ?? string.Empty,
            initial?.DataType ?? string.Empty,
            initial?.Description ?? string.Empty);

        if (dialog.ShowDialog() != true) return null;

        return new SharedParameterInput(dialog.ParameterName, dialog.DataType, dialog.Description);
    }
}

/// <summary>
///     The user-entered values for a shared parameter.
/// </summary>
public sealed class SharedParameterInput
{
    public SharedParameterInput(string name, string dataType, string description)
    {
        Name = name;
        DataType = dataType;
        Description = description;
    }

    public string Name { get; }

    public string DataType { get; }

    public string Description { get; }
}
