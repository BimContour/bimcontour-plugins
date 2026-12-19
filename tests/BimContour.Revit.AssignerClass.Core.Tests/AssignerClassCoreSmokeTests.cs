using BimContour.Revit.AssignerClass.Core.Tree;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class AssignerClassCoreSmokeTests
{
    [Test]
    public async Task CoreAssemblyIsVisible()
    {
        // Реальная проверка, что Core-сборка грузится, а не вакуумная: трогаем её тип.
        await Assert.That(typeof(CodeTreeBuilder).Assembly.GetName().Name).IsEqualTo("BimContour.Revit.AssignerClass.Core");
    }
}
