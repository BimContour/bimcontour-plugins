using System.Text.Json;
using BimContour.Revit.AssignerClass.Core.Library;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class AtomicFileTests
{
    [Test]
    public async Task ParallelWrites_SamePath_DoNotConflictAndKeepOneValidPayload()
    {
        var directory = Path.Combine(Path.GetTempPath(), "assigner-atomic-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var path = Path.Combine(directory, "file.json");
            var first = "{\"writer\":1}";
            var second = "{\"writer\":2}";

            await Task.WhenAll(
                Task.Run(() => AtomicFile.WriteAllText(path, first)),
                Task.Run(() => AtomicFile.WriteAllText(path, second)));

            var content = File.ReadAllText(path);

            await Assert.That(content == first || content == second).IsTrue();

            using var document = JsonDocument.Parse(content);
            var writer = document.RootElement.GetProperty("writer").GetInt32();

            await Assert.That(writer == 1 || writer == 2).IsTrue();
            await Assert.That(Directory.GetFiles(directory, "*.tmp", SearchOption.TopDirectoryOnly).Length)
                .IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
