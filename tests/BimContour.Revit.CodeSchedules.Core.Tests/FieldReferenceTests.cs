using BimContour.Revit.CodeSchedules.Core.SemanticModel;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     Parses the report model's Tangl field paths into the element property the plugin reads:
///     an instance parameter, a type parameter, the category, the name, a bounding-box side or a
///     material quantity.
/// </summary>
public sealed class FieldReferenceTests
{
    [Test]
    public async Task Parse_TypeParameterInBrackets()
    {
        var field = FieldReference.Parse("Pars.Тип.Pars['Описание по классификатору']");

        await Assert.That(field.Kind).IsEqualTo(FieldReferenceKind.TypeParameter);
        await Assert.That(field.ParameterName).IsEqualTo("Описание по классификатору");
        await Assert.That(field.IsKnown).IsTrue();
    }

    [Test]
    public async Task Parse_TypeParameterWithoutBrackets()
    {
        var field = FieldReference.Parse("Pars.Тип.Pars.Толщина");

        await Assert.That(field.Kind).IsEqualTo(FieldReferenceKind.TypeParameter);
        await Assert.That(field.ParameterName).IsEqualTo("Толщина");
    }

    [Test]
    public async Task Parse_InstanceParameterInBrackets()
    {
        var field = FieldReference.Parse("Pars['Demo_Подземная часть (0 или 1)']");

        await Assert.That(field.Kind).IsEqualTo(FieldReferenceKind.InstanceParameter);
        await Assert.That(field.ParameterName).IsEqualTo("Demo_Подземная часть (0 или 1)");
    }

    [Test]
    public async Task Parse_InstanceParameterWithoutBrackets()
    {
        var field = FieldReference.Parse("Pars.Demo_Назначение");

        await Assert.That(field.Kind).IsEqualTo(FieldReferenceKind.InstanceParameter);
        await Assert.That(field.ParameterName).IsEqualTo("Demo_Назначение");
    }

    [Test]
    public async Task Parse_SpecialProperties()
    {
        await Assert.That(FieldReference.Parse("Category").Kind).IsEqualTo(FieldReferenceKind.Category);
        await Assert.That(FieldReference.Parse("Name").Kind).IsEqualTo(FieldReferenceKind.ElementName);
        await Assert.That(FieldReference.Parse("Boundings.Bottom").Kind).IsEqualTo(FieldReferenceKind.Bounding);
        await Assert.That(FieldReference.Parse("Boundings.Bottom").ParameterName).IsEqualTo("Bottom");
        await Assert.That(FieldReference.Parse("Materials.0.Volume").Kind).IsEqualTo(FieldReferenceKind.Material);
    }

    [Test]
    public async Task Parse_NestedParameterPath_IsUnknown()
    {
        var field = FieldReference.Parse("Pars.Профиль.Pars.Demo_Периметр");

        await Assert.That(field.Kind).IsEqualTo(FieldReferenceKind.Unknown);
        await Assert.That(field.IsKnown).IsFalse();
        await Assert.That(field.DisplayName).IsEqualTo("Pars.Профиль.Pars.Demo_Периметр");
    }

    [Test]
    public async Task Parse_Empty_IsUnknown()
    {
        var field = FieldReference.Parse("  ");

        await Assert.That(field.Kind).IsEqualTo(FieldReferenceKind.Unknown);
    }

    [Test]
    public async Task Operators_MapReportNames()
    {
        await Assert.That(ComparisonOperators.Parse("eq")).IsEqualTo(ComparisonOperator.Equals);
        await Assert.That(ComparisonOperators.Parse("in")).IsEqualTo(ComparisonOperator.In);
        await Assert.That(ComparisonOperators.Parse("contains")).IsEqualTo(ComparisonOperator.Contains);
        await Assert.That(ComparisonOperators.Parse("neq")).IsEqualTo(ComparisonOperator.NotEquals);
        await Assert.That(ComparisonOperators.Parse("gt")).IsEqualTo(ComparisonOperator.GreaterThan);
        await Assert.That(ComparisonOperators.Parse("unknown")).IsEqualTo(ComparisonOperator.Unknown);
    }
}
