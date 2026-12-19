namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     How the run picks the doors it processes, by the value of the configured door filter
///     parameter (default «Код по классификатору»).
/// </summary>
public enum DoorFilterMode
{
    /// <summary>Every door of the document is processed; the filter parameter is not read.</summary>
    All,

    /// <summary>Only doors whose filter parameter has a non-empty value.</summary>
    HasValue,

    /// <summary>Only doors whose filter parameter equals <see cref="PurposeRuleSet.DoorFilterValue"/>.</summary>
    Equals
}
