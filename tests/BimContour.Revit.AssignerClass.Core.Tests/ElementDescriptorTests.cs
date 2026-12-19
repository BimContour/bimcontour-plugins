using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class ElementDescriptorTests
{
    [Test]
    public async Task Ctor_WithoutGeometryArguments_LeavesThemNull()
    {
        var descriptor = Minimal();

        await Assert.That(descriptor.RoomNames).IsNull();
        await Assert.That(descriptor.ElevationAboveLevel).IsNull();
        await Assert.That(descriptor.Neighbours).IsNull();
    }

    [Test]
    public async Task Ctor_StoresGeometryValues()
    {
        var descriptor = new ElementDescriptor(
            123, "type-1", "OST_Walls", "Стены", "Базовая стена", "Стена 200",
            roomNames: "Кухня / Коридор",
            elevationAboveLevel: "+1.20 м над отметкой уровня",
            neighbours: "Стены, Двери");

        await Assert.That(descriptor.RoomNames).IsEqualTo("Кухня / Коридор");
        await Assert.That(descriptor.ElevationAboveLevel).IsEqualTo("+1.20 м над отметкой уровня");
        await Assert.That(descriptor.Neighbours).IsEqualTo("Стены, Двери");
    }

    [Test]
    public async Task Ctor_GeometryFieldsDoNotChangeExistingOptionalDefaults()
    {
        var descriptor = Minimal();

        await Assert.That(descriptor.CurrentTypeCode).IsNull();
        await Assert.That(descriptor.Materials.Count).IsEqualTo(0);
        await Assert.That(descriptor.LevelName).IsNull();
        await Assert.That(descriptor.BoundingBoxDims).IsEqualTo(string.Empty);
        await Assert.That(descriptor.HostName).IsNull();
        await Assert.That(descriptor.ElementName).IsNull();
        await Assert.That(descriptor.TypeElementId).IsEqualTo(0);
    }

    [Test]
    public async Task ForInstanceOf_CopiesEveryTypeField()
    {
        var type = TypeDescriptor();

        var instance = ElementDescriptor.ForInstanceOf(type, 456);

        await Assert.That(instance.ElementId).IsEqualTo(456);
        await Assert.That(instance.TypeId).IsEqualTo("type-1");
        await Assert.That(instance.TypeElementId).IsEqualTo(777);
        await Assert.That(instance.Category).IsEqualTo("OST_Walls");
        await Assert.That(instance.CategoryDisplayName).IsEqualTo("Стены");
        await Assert.That(instance.FamilyName).IsEqualTo("Базовая стена");
        await Assert.That(instance.TypeName).IsEqualTo("Стена 200");
        await Assert.That(instance.CurrentTypeCode).IsEqualTo("21.02.01");
        await Assert.That(instance.Materials.Count).IsEqualTo(2);
        await Assert.That(instance.Materials[0]).IsEqualTo("Бетон");
        await Assert.That(instance.Materials[1]).IsEqualTo("Металл");
        await Assert.That(instance.LevelName).IsEqualTo("Уровень 2");
        await Assert.That(instance.BoundingBoxDims).IsEqualTo("3000 x 200 x 5000");
        await Assert.That(instance.HostName).IsEqualTo("Стена-основа");
        await Assert.That(instance.ElementName).IsEqualTo("Стена 200 (представитель)");
    }

    [Test]
    public async Task ForInstanceOf_LeavesSpatialFieldsNull()
    {
        var type = TypeDescriptor();

        await Assert.That(type.RoomNames).IsEqualTo("Кухня / Коридор");

        var instance = ElementDescriptor.ForInstanceOf(type, 456);

        await Assert.That(instance.RoomNames).IsNull();
        await Assert.That(instance.ElevationAboveLevel).IsNull();
        await Assert.That(instance.Neighbours).IsNull();
    }

    [Test]
    public async Task ForInstanceOf_InstanceIdNeedNotMatchRepresentativeId()
    {
        var type = TypeDescriptor();

        var instance = ElementDescriptor.ForInstanceOf(type, 999);

        await Assert.That(type.ElementId).IsEqualTo(123);
        await Assert.That(instance.ElementId).IsEqualTo(999);
        await Assert.That(instance.TypeId).IsEqualTo(type.TypeId);
        await Assert.That(instance.TypeElementId).IsEqualTo(type.TypeElementId);
    }

    [Test]
    public async Task ForInstanceOf_NullTypeDescriptor_Throws()
    {
        await Assert.That(() => ElementDescriptor.ForInstanceOf(null!, 1))
            .Throws<ArgumentNullException>();
    }

    private static ElementDescriptor TypeDescriptor()
    {
        return new ElementDescriptor(
            123, "type-1", "OST_Walls", "Стены", "Базовая стена", "Стена 200",
            currentTypeCode: "21.02.01",
            materials: ["Бетон", "Металл"],
            levelName: "Уровень 2",
            boundingBoxDims: "3000 x 200 x 5000",
            hostName: "Стена-основа",
            elementName: "Стена 200 (представитель)",
            typeElementId: 777,
            roomNames: "Кухня / Коридор",
            elevationAboveLevel: "+1.20 м над отметкой уровня",
            neighbours: "Стены, Двери");
    }

    private static ElementDescriptor Minimal()
    {
        return new ElementDescriptor(123, "type-1", "OST_Walls", "Стены", "Базовая стена", "Стена 200");
    }
}
