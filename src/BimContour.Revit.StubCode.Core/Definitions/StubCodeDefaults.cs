namespace BimContour.Revit.StubCode.Core.Definitions;

/// <summary>
///     The default values of «Элементы без геометрии»: the classifier-code parameter and the stub code written
///     to the elements that cannot be shown in a 3D view.
/// </summary>
public static class StubCodeDefaults
{
    /// <summary>The default name of the text type parameter holding the classifier code.</summary>
    public const string ParameterName = "Код по классификатору";

    /// <summary>The default stub code of an element that is not visible in 3D.</summary>
    public const string StubCode = "999";
}
