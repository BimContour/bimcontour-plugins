using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.ModelInitializator.Core.Serialization;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the legacy directory-backed template library (read and delete).
/// </summary>
public sealed class TemplateLibraryTests
{
    private const string ScheduleJson =
        "{\"type\":\"schedule\",\"name\":\"Ведомость\",\"category\":\"OST_Rooms\",\"fields\":[],\"filters\":[],\"sortGroup\":[]}";

    private const string ViewJson =
        "{\"type\":\"view\",\"name\":\"План\",\"viewType\":\"FloorPlan\",\"scale\":100}";

    private string _root = null!;

    [Before(Test)]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "ModelInitializator.Tests", Guid.NewGuid().ToString("N"));
    }

    [After(Test)]
    public void DeleteRoot()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task LoadAll_ReturnsTemplatesFromBothFolders()
    {
        Write("Спецификации", "Ведомость.json", ScheduleJson);
        Write("Виды", "План.json", ViewJson);

        var items = Library().LoadAll();

        await Assert.That(items.Count).IsEqualTo(2);
        await Assert.That(items[0].Template.Name).IsEqualTo("Ведомость");
        await Assert.That(items[1].Template.Name).IsEqualTo("План");
    }

    [Test]
    public async Task LoadAll_MissingFolders_ReturnsEmpty()
    {
        var items = Library().LoadAll();

        await Assert.That(items.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Delete_RemovesFile()
    {
        Write("Спецификации", "Ведомость.json", ScheduleJson);
        var item = Library().LoadAll()[0];

        Library().Delete(item.FilePath);

        await Assert.That(File.Exists(item.FilePath)).IsFalse();
    }

    private TemplateLibrary Library()
    {
        return new TemplateLibrary(_root, new TemplateSerializer());
    }

    private void Write(string folder, string fileName, string json)
    {
        var directory = Path.Combine(_root, folder);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, fileName), json);
    }
}
