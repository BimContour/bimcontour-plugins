using BimContour.Revit.ModelComparer.Core.Parameters;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The parameter value snapshot of one element: the element id, the values keyed by the parameter
///     name, the trim and the empty result of a missing parameter.
/// </summary>
public sealed class ElementParameterValuesTests
{
    [Test]
    public async Task Constructor_ExposesTheElementId()
    {
        var values = new ElementParameterValues(42, new Dictionary<string, string>());

        await Assert.That(values.ElementId).IsEqualTo(42L);
    }

    [Test]
    public async Task ValueOf_ReturnsTheTrimmedValue()
    {
        var values = new ElementParameterValues(1, new Dictionary<string, string>
        {
            ["Demo_Номер корпуса"] = "  1  "
        });

        await Assert.That(values.ValueOf("Demo_Номер корпуса")).IsEqualTo("1");
    }

    [Test]
    public async Task ValueOf_MissingParameter_IsEmpty()
    {
        var values = new ElementParameterValues(1, new Dictionary<string, string>
        {
            ["Demo_Номер корпуса"] = "1"
        });

        await Assert.That(values.ValueOf("Demo_Тип помещения")).IsEqualTo(string.Empty);
        await Assert.That(values.ValueOf(null)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ValueOf_WhitespaceAndNullValues_AreEmpty()
    {
        var values = new ElementParameterValues(1, new Dictionary<string, string>
        {
            ["Пусто"] = "   ",
            ["Null"] = null!
        });

        await Assert.That(values.ValueOf("Пусто")).IsEqualTo(string.Empty);
        await Assert.That(values.ValueOf("Null")).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Constructor_NullValueMap_ThrowsArgumentNullException()
    {
        await Assert.That(() => new ElementParameterValues(1, null!)).Throws<ArgumentNullException>();
    }
}
