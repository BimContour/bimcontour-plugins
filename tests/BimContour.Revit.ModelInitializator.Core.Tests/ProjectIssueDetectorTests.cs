using System.Text;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Core.Library;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the detection of divergences between ФОП definitions and the shared
///     parameters present in a document.
/// </summary>
public sealed class ProjectIssueDetectorTests
{
    private readonly ProjectIssueDetector _detector = new();

    [Test]
    public async Task Detect_CleanMatch_ReturnsNoIssues()
    {
        var definition = Definition("Код по классификатору");
        var documentNames = new Dictionary<Guid, string> { [definition.Guid] = definition.Name };

        var issues = _detector.Detect(new[] { definition }, documentNames);

        await Assert.That(issues.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Detect_NameDiffersOnlyInCase_ReturnsNoIssues()
    {
        var definition = Definition("Mark");
        var documentNames = new Dictionary<Guid, string> { [definition.Guid] = "mark" };

        var issues = _detector.Detect(new[] { definition }, documentNames);

        await Assert.That(issues.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Detect_MojibakeName_ReturnsNameDamaged()
    {
        var definition = Definition("Код по классификатору");
        var documentNames = new Dictionary<Guid, string>
        {
            [definition.Guid] = Mojibake(definition.Name)
        };

        var issues = _detector.Detect(new[] { definition }, documentNames);

        await Assert.That(issues[definition.Guid].Kind).IsEqualTo(ProjectIssueKind.NameDamaged);
    }

    [Test]
    public async Task Detect_RenamedParameter_ReturnsRenamedWithDocumentName()
    {
        var definition = Definition("Старое имя");
        var documentNames = new Dictionary<Guid, string> { [definition.Guid] = "Новое имя" };

        var issues = _detector.Detect(new[] { definition }, documentNames);

        await Assert.That(issues[definition.Guid].Kind).IsEqualTo(ProjectIssueKind.Renamed);
        await Assert.That(issues[definition.Guid].ProjectName).IsEqualTo("Новое имя");
    }

    [Test]
    public async Task Detect_SameNameUnderAnotherGuid_ReturnsGuidMismatch()
    {
        var definition = Definition("Код по классификатору");
        var documentNames = new Dictionary<Guid, string> { [Guid.NewGuid()] = definition.Name };

        var issues = _detector.Detect(new[] { definition }, documentNames);

        await Assert.That(issues[definition.Guid].Kind).IsEqualTo(ProjectIssueKind.GuidMismatch);
    }

    [Test]
    public async Task Detect_ProjectParameterWithSameName_ReturnsNoIssue()
    {
        var definition = Definition("Код по классификатору");

        // A project parameter has no GUID and is not part of the shared parameter map.
        var issues = _detector.Detect(new[] { definition }, new Dictionary<Guid, string>());

        await Assert.That(issues.Count).IsEqualTo(0);
    }

    private static SharedParameterDefinition Definition(string name)
    {
        return new SharedParameterDefinition(
            new Guid("2f3a1c9e-0000-0000-0000-000000000001"),
            name,
            "TEXT",
            string.Empty,
            "Прочее",
            string.Empty);
    }

    private static string Mojibake(string name)
    {
        return SharedParameterFileEncoding.Ansi.GetString(Encoding.UTF8.GetBytes(name));
    }
}
