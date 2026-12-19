using System.Collections.Generic;
using BimContour.Revit.ModelInitializator.Core.Conflicts;
using BimContour.Revit.ModelInitializator.Core.Naming;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Resolves a name conflict with the shared dialog and unique-name logic, shared by the
///     reference-library tabs and the template-files tab. Must be called on the UI thread outside
///     a Revit API context: the conflict prompt is a modal dialog.
/// </summary>
public static class NameConflictResolver
{
    /// <summary>
    ///     Returns the name the element will bear and whether the existing same-name element is
    ///     overwritten, or <see langword="null" /> when the element is skipped or the dialog dismissed.
    /// </summary>
    public static (string? Name, bool Overwrite) Resolve(
        ConflictDialogService conflicts,
        NameConflict nameConflict,
        string name,
        IReadOnlyCollection<string> existing)
    {
        if (!existing.Contains(name)) return (name, false);

        var resolution = conflicts.Prompt(name);
        if (resolution is null) return (null, false);

        var decision = nameConflict.Resolve(name, resolution.Value, existing);
        return decision.Create
            ? (decision.Name, resolution == ConflictResolution.Overwrite)
            : (null, false);
    }
}
