using BimContour.Revit.WallByFace.Core.Results;
using BimContour.Revit.WallByFace.Core.Targets;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>
///     The results table texts: the status labels, the run summary of the wall and the profile modes,
///     and the target category names.
/// </summary>
public class BuildTextTests
{
    [Test]
    public async Task Walls_Summary_Counts_Walls_Skips_And_Errors()
    {
        var built = new BuildRow(1, "Стены", "A", "F", "T", "Уровень 1");
        built.Status = BuildStatus.Built;
        built.CreatedIds.AddRange(new long[] { 10, 11 });
        built.AreaSquareMeters = 12.25;

        var skipped = new BuildRow(2, "Стены", "B", "F", "T", "Уровень 1");
        skipped.Status = BuildStatus.Skipped;
        skipped.Message = "Нет подходящих граней";

        var error = new BuildRow(3, "Стены", "C", "F", "T", "Уровень 1");
        error.Status = BuildStatus.Error;
        error.Message = "Нет геометрии";

        var text = BuildText.Summary(new[] { built, skipped, error }, TargetKind.Walls);

        await Assert.That(text).IsEqualTo("Элементов: 3; стен: 2; пропущено: 1; ошибок: 1; площадь: 12.25 м²");
    }

    [Test]
    public async Task Walls_Summary_Without_Walls_Omits_Area()
    {
        var skipped = new BuildRow(1, "Стены", "A", "F", "T", "Уровень 1")
        {
            Status = BuildStatus.Skipped
        };

        var text = BuildText.Summary(new[] { skipped }, TargetKind.Walls);

        await Assert.That(text).IsEqualTo("Элементов: 1; стен: 0; пропущено: 1; ошибок: 0");
    }

    [Test]
    public async Task Walls_Summary_Of_The_Edge_Basis_Shows_The_Belt_Length()
    {
        var built = new BuildRow(1, "Ограждения", "Ограждение 1", string.Empty, "Тип 1", "Уровень 1")
        {
            Status = BuildStatus.Built
        };
        built.CreatedIds.AddRange(new long[] { 30, 31 });
        built.LengthMeters = 7.5;

        var text = BuildText.Summary(new[] { built }, TargetKind.Walls);

        await Assert.That(text).IsEqualTo("Элементов: 1; стен: 2; пропущено: 0; ошибок: 0; длина: 7.5 м");
    }

    [Test]
    public async Task Fascia_Summary_Is_The_Profile_Summary_Of_The_Wall_Sweep()
    {
        var built = new BuildRow(1, "Крыши", "Крыша 1", string.Empty, "Тип 1", "Уровень 1")
        {
            Status = BuildStatus.Built
        };
        built.CreatedIds.AddRange(new long[] { 40, 41 });
        built.LengthMeters = 9.5;

        var text = BuildText.Summary(new[] { built }, TargetKind.Fascia);

        await Assert.That(text).IsEqualTo("Элементов: 1; профилей: 2; длина: 9.5 м; пропущено: 0; ошибок: 0");
    }

    [Test]
    public async Task Wall_Basis_Values_Stay_Stable_For_The_Settings_File()
    {
        // The settings file stores the number: an old file without the property must read as faces.
        var faces = (int)WallBasis.Faces;
        var edges = (int)WallBasis.Edges;

        await Assert.That(faces).IsEqualTo(0);
        await Assert.That(edges).IsEqualTo(1);
    }

    [Test]
    public async Task Profiles_Summary_Counts_Profiles_Length_Skips_And_Errors()
    {
        var built = new BuildRow(1, "Крыши", "Крыша 1", string.Empty, "Тип 1", "Уровень 1");
        built.Status = BuildStatus.Built;
        built.CreatedIds.AddRange(new long[] { 20, 21, 22 });
        built.LengthMeters = 8.4;

        var skipped = new BuildRow(2, "Крыши", "Крыша 2", string.Empty, "Тип 1", "Уровень 1");
        skipped.Status = BuildStatus.Skipped;
        skipped.Message = "Нет нижних кромок у элемента";

        var error = new BuildRow(3, "Крыши", "Крыша 3", string.Empty, "Тип 1", "Уровень 1");
        error.Status = BuildStatus.Error;
        error.Message = "Revit отменил построение";

        var text = BuildText.Summary(new[] { built, skipped, error }, TargetKind.Gutter);

        await Assert.That(text).IsEqualTo("Элементов: 3; профилей: 3; длина: 8.4 м; пропущено: 1; ошибок: 1");
    }

    [Test]
    public async Task Profiles_Summary_Without_Profiles_Shows_Zero_Length()
    {
        var skipped = new BuildRow(1, "Перекрытия", "Плита", string.Empty, "Тип 1", "Уровень 1")
        {
            Status = BuildStatus.Skipped
        };

        var text = BuildText.Summary(new[] { skipped }, TargetKind.SlabEdge);

        await Assert.That(text).IsEqualTo("Элементов: 1; профилей: 0; длина: 0 м; пропущено: 1; ошибок: 0");
    }

    [Test]
    public async Task Profiles_Summary_Rounds_The_Total_Length()
    {
        var built = new BuildRow(1, "Крыши", "Крыша", string.Empty, "Тип 1", "Уровень 1");
        built.Status = BuildStatus.Built;
        built.CreatedIds.Add(20);
        built.LengthMeters = 12.3456;

        var text = BuildText.Summary(new[] { built }, TargetKind.Gutter);

        await Assert.That(text).IsEqualTo("Элементов: 1; профилей: 1; длина: 12.346 м; пропущено: 0; ошибок: 0");
    }

    [Test]
    public async Task Gutter_Summary_Is_The_Profile_Summary()
    {
        var built = new BuildRow(1, "Крыши", "Крыша", string.Empty, "Тип 1", "Уровень 1");
        built.Status = BuildStatus.Built;
        built.CreatedIds.AddRange(new long[] { 20, 21 });
        built.LengthMeters = 5.0;

        var text = BuildText.Summary(new[] { built }, TargetKind.Gutter);

        await Assert.That(text).IsEqualTo("Элементов: 1; профилей: 2; длина: 5 м; пропущено: 0; ошибок: 0");
    }

    [Test]
    public async Task Summary_Rejects_Null_Rows()
    {
        await Assert.That(() => BuildText.Summary(null!, TargetKind.Walls)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Status_Labels_Are_Russian()
    {
        await Assert.That(BuildText.StatusLabel(BuildStatus.Found)).IsEqualTo("Найден");
        await Assert.That(BuildText.StatusLabel(BuildStatus.Built)).IsEqualTo("Построено");
        await Assert.That(BuildText.StatusLabel(BuildStatus.Skipped)).IsEqualTo("Пропущен");
        await Assert.That(BuildText.StatusLabel(BuildStatus.Error)).IsEqualTo("Ошибка");
    }

    [Test]
    public async Task Target_Names_Are_Russian()
    {
        await Assert.That(TargetText.Name(TargetKind.Walls)).IsEqualTo("Стены");
        await Assert.That(TargetText.Name(TargetKind.Fascia)).IsEqualTo("Выступающий профиль");
        await Assert.That(TargetText.Name(TargetKind.Gutter)).IsEqualTo("Желоб");
        await Assert.That(TargetText.Name(TargetKind.SlabEdge)).IsEqualTo("Краевой выступ");
    }

    [Test]
    public async Task Target_Values_Stay_Stable_For_The_Settings_File()
    {
        // The settings file stores the number: an old file must keep its meaning after the enum grows.
        var walls = (int)TargetKind.Walls;
        var fascia = (int)TargetKind.Fascia;
        var gutter = (int)TargetKind.Gutter;
        var slabEdge = (int)TargetKind.SlabEdge;

        await Assert.That(walls).IsEqualTo(0);
        await Assert.That(fascia).IsEqualTo(1);
        await Assert.That(gutter).IsEqualTo(2);
        await Assert.That(slabEdge).IsEqualTo(3);
    }

    [Test]
    public async Task Target_Host_Names_Are_For_Messages()
    {
        await Assert.That(TargetText.HostName(TargetKind.Fascia)).IsEqualTo("стена");
        await Assert.That(TargetText.HostName(TargetKind.Gutter)).IsEqualTo("крыша");
        await Assert.That(TargetText.HostName(TargetKind.SlabEdge)).IsEqualTo("перекрытие");
        await Assert.That(TargetText.HostName(TargetKind.Walls)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Only_The_Profile_Targets_Create_Profiles()
    {
        await Assert.That(TargetText.IsProfile(TargetKind.Walls)).IsFalse();
        await Assert.That(TargetText.IsProfile(TargetKind.Fascia)).IsTrue();
        await Assert.That(TargetText.IsProfile(TargetKind.Gutter)).IsTrue();
        await Assert.That(TargetText.IsProfile(TargetKind.SlabEdge)).IsTrue();
    }

    [Test]
    public async Task Only_The_Walls_Target_Creates_Walls()
    {
        // «Выступающий профиль» is a wall sweep hosted on a wall, not a wall: only the walls target
        // creates walls of the «Стены» category.
        await Assert.That(TargetText.CreatesWalls(TargetKind.Walls)).IsTrue();
        await Assert.That(TargetText.CreatesWalls(TargetKind.Fascia)).IsFalse();
        await Assert.That(TargetText.CreatesWalls(TargetKind.Gutter)).IsFalse();
        await Assert.That(TargetText.CreatesWalls(TargetKind.SlabEdge)).IsFalse();
    }
}
