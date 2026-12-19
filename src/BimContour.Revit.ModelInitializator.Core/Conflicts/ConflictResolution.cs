namespace BimContour.Revit.ModelInitializator.Core.Conflicts;

/// <summary>
///     The user's choice when a name already exists: replace it, leave it, or create a suffixed copy.
/// </summary>
public enum ConflictResolution
{
    Overwrite,
    Skip,
    Duplicate
}
