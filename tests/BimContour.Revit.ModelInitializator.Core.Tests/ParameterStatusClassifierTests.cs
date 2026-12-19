using System;
using System.Collections.Generic;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Core.Library;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the parameter presence classifier.
/// </summary>
public sealed class ParameterStatusClassifierTests
{
    private readonly ParameterStatusClassifier _classifier = new ParameterStatusClassifier();

    private static readonly Guid Guid = new Guid("2f3a1c9e-0000-0000-0000-000000000001");

    private static readonly SharedParameterDefinition Definition = new SharedParameterDefinition(
        Guid, "Mark", "TEXT", "", "Identity Data", "Марка элемента");

    private static readonly IReadOnlyDictionary<Guid, string> TypeKeys =
        new Dictionary<Guid, string> { [Guid] = "autodesk.spec:spec.string-2.0.0" };

    private static readonly ISet<string> NoDuplicates =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    [Test]
    public async Task Classify_AbsentWhenNameMissing()
    {
        var existing = new Dictionary<string, string> { ["Area"] = "autodesk.spec.aec:area-2.0.0" };

        var presence = _classifier.Classify(new[] { Definition }, TypeKeys, existing, NoDuplicates);

        await Assert.That(presence[Guid]).IsEqualTo(ParameterPresence.Absent);
    }

    [Test]
    public async Task Classify_FullyCorrectWhenNameAndTypeMatch()
    {
        var existing = new Dictionary<string, string> { ["Mark"] = "autodesk.spec:spec.string-2.0.0" };

        var presence = _classifier.Classify(new[] { Definition }, TypeKeys, existing, NoDuplicates);

        await Assert.That(presence[Guid]).IsEqualTo(ParameterPresence.FullyCorrect);
    }

    [Test]
    public async Task Classify_PartiallyCorrectWhenTypeDiffers()
    {
        var existing = new Dictionary<string, string> { ["Mark"] = "autodesk.spec.aec:length-2.0.0" };

        var presence = _classifier.Classify(new[] { Definition }, TypeKeys, existing, NoDuplicates);

        await Assert.That(presence[Guid]).IsEqualTo(ParameterPresence.PartiallyCorrect);
    }

    [Test]
    public async Task Classify_NameComparisonIsCaseInsensitive()
    {
        var existing = new Dictionary<string, string> { ["mark"] = "autodesk.spec:spec.string-2.0.0" };

        var presence = _classifier.Classify(new[] { Definition }, TypeKeys, existing, NoDuplicates);

        await Assert.That(presence[Guid]).IsEqualTo(ParameterPresence.FullyCorrect);
    }

    [Test]
    public async Task Classify_DuplicateWhenNameBoundMultipleTimes()
    {
        var existing = new Dictionary<string, string> { ["Mark"] = "autodesk.spec:spec.string-2.0.0" };
        var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Mark" };

        var presence = _classifier.Classify(new[] { Definition }, TypeKeys, existing, duplicates);

        await Assert.That(presence[Guid]).IsEqualTo(ParameterPresence.Duplicate);
    }
}
