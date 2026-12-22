namespace BimContour.Revit.CurtainWallRounding.Models;

/// <summary>The outcome or preview state of one curtain wall in the results table.</summary>
public enum RoundingRowStatus
{
    /// <summary>The wall is planned to get a rounded length; the model is not changed yet.</summary>
    Planned,

    /// <summary>The wall length is already a multiple of five within the tolerance.</summary>
    AlreadyMultiple,

    /// <summary>The wall is skipped: its geometry cannot be rounded by this module.</summary>
    Unsupported,

    /// <summary>The wall was rounded in the committed transaction.</summary>
    Rounded,

    /// <summary>The wall could not be rounded; <see cref="RoundingRow.Detail" /> holds the reason.</summary>
    Error,

    /// <summary>The wall's workset is not owned by the current user and could not be checked out.</summary>
    WorksetNotEditable,

    /// <summary>The element id no longer resolves to a curtain wall in the document.</summary>
    NotFound
}
