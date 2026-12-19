namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     The group under which a shared parameter appears in the element properties when it is bound
///     into a document. Mapped to a Revit <c>GroupTypeId</c> at the Revit boundary.
/// </summary>
public enum ParameterTargetGroup
{
    IdentityData,
    Geometry,
    Text,
    Construction,
    Graphics,
    Materials,
    Data,
    Other
}
