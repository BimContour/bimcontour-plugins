using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

public sealed class ElementSnapshotTests
{
    [Test]
    public async Task Constructor_ExposesEveryField()
    {
        var snapshot = new ElementSnapshot(
            elementId: 42,
            uniqueId: "uid-42",
            categoryName: "Стены",
            familyName: "Базовая стена",
            typeName: "Стена 200",
            name: "Стена",
            levelName: "Уровень 1",
            classificationCode: "01.02");

        await Assert.That(snapshot.ElementId).IsEqualTo(42L);
        await Assert.That(snapshot.UniqueId).IsEqualTo("uid-42");
        await Assert.That(snapshot.CategoryName).IsEqualTo("Стены");
        await Assert.That(snapshot.FamilyName).IsEqualTo("Базовая стена");
        await Assert.That(snapshot.TypeName).IsEqualTo("Стена 200");
        await Assert.That(snapshot.Name).IsEqualTo("Стена");
        await Assert.That(snapshot.LevelName).IsEqualTo("Уровень 1");
        await Assert.That(snapshot.ClassificationCode).IsEqualTo("01.02");
    }

    [Test]
    public async Task ClassificationCode_IsTrimmed()
    {
        var snapshot = new ElementSnapshot(1, "uid-1", "Стены", "Семейство", "Тип", "Имя", "Уровень", "  01.02  ");

        await Assert.That(snapshot.ClassificationCode).IsEqualTo("01.02");
    }

    [Test]
    public async Task ClassificationCode_Null_BecomesEmpty()
    {
        var snapshot = new ElementSnapshot(1, "uid-1", "Стены", "Семейство", "Тип", "Имя", "Уровень");

        await Assert.That(snapshot.ClassificationCode).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ClassificationCode_WhitespaceOnly_BecomesEmpty()
    {
        var snapshot = new ElementSnapshot(1, "uid-1", "Стены", "Семейство", "Тип", "Имя", "Уровень", "   ");

        await Assert.That(snapshot.ClassificationCode).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task IsRoom_IsFalseByDefault()
    {
        var snapshot = new ElementSnapshot(1, "uid-1", "Стены", "Семейство", "Тип", "Имя", "Уровень");

        await Assert.That(snapshot.IsRoom).IsFalse();
    }

    [Test]
    public async Task IsRoom_IsExposedWhenPassed()
    {
        var snapshot = new ElementSnapshot(
            1, "uid-1", "Помещения", "Семейство", "Тип", "Имя", "Уровень",
            classificationCode: "12.03",
            isRoom: true);

        await Assert.That(snapshot.IsRoom).IsTrue();
        await Assert.That(snapshot.ClassificationCode).IsEqualTo("12.03");
    }
}
