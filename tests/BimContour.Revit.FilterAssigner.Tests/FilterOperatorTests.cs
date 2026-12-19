using System.Linq;
using BimContour.Revit.FilterAssigner.ViewModels;
using BimContour.Revit.Ui.Core.ElementFilter;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Tests for the operator choices of the filter builder: the presence operator
///     «Параметр существует» is offered and turns the value and tolerance cells off.
/// </summary>
public sealed class FilterOperatorTests : RevitApiTest
{
    [Test]
    public async Task PresenceOperator_IsOffered()
    {
        var option = FilterOperatorOption.All.Single(candidate => candidate.Value == ParameterRuleOperator.Exists);

        await Assert.That(option.Label).IsEqualTo("Параметр существует");
    }

    [Test]
    public async Task PresenceOperator_DisablesValueAndTolerance()
    {
        var row = new FilterRuleRowViewModel(
            FilterOperatorOption.All.First(candidate => candidate.Value == ParameterRuleOperator.Contains),
            "0.0001");

        await Assert.That(row.IsValueRelevant).IsTrue();

        row.Operator = FilterOperatorOption.All.Single(candidate => candidate.Value == ParameterRuleOperator.Exists);

        await Assert.That(row.IsValueRelevant).IsFalse();
    }
}
