using BimContour.Revit.WallByFace.Core.Parameters;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>
///     The parameter transfer settings: the target parameter name of a row defaults to the source name, so
///     the user only fills the right column when the names differ.
/// </summary>
public class ParameterMappingTests
{
    [Test]
    public async Task Empty_Target_Name_Copies_To_The_Same_Parameter()
    {
        var mapping = new ParameterMapping("Комментарии");

        await Assert.That(mapping.EffectiveTargetName).IsEqualTo("Комментарии");
    }

    [Test]
    public async Task Explicit_Target_Name_Wins()
    {
        var mapping = new ParameterMapping("Марка", "Demo_Марка");

        await Assert.That(mapping.EffectiveTargetName).IsEqualTo("Demo_Марка");
    }

    [Test]
    public async Task Whitespace_Target_Name_Means_The_Same_Parameter()
    {
        var mapping = new ParameterMapping("Марка", "   ");

        await Assert.That(mapping.EffectiveTargetName).IsEqualTo("Марка");
    }
}
