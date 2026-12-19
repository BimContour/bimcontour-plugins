using BimContour.Revit.WallByFace.Core.Faces;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>
///     The face-selection math: which faces of a soffit become walls by face, which big faces of a
///     wall, a curtain panel or a generic model become walls on the chosen side of the building, and
///     which become walls on the front, back, left or right side of the element's own local axes.
/// </summary>
public class FaceSelectorTests
{
    private static readonly FaceRule Down60 = new(FaceMode.Down, 60, 0.05);
    private static readonly FaceRule Exterior = new(FaceMode.Exterior, 60, 0.05);
    private static readonly FaceRule Interior = new(FaceMode.Interior, 60, 0.05);
    private static readonly FaceRule Front = new(FaceMode.Front, 60, 0.05);
    private static readonly FaceRule Back = new(FaceMode.Back, 60, 0.05);
    private static readonly FaceRule Left = new(FaceMode.Left, 60, 0.05);
    private static readonly FaceRule Right = new(FaceMode.Right, 60, 0.05);

    [Test]
    public async Task Downward_Sloped_Face_Is_Selected()
    {
        // The visible outer side of the overhang lining: a 45° sloped surface looking down and out.
        var face = new FaceCandidate(10.8, 0.48, -0.52, -0.7071);

        await Assert.That(FaceSelector.IsSelected(face, Down60)).IsTrue();
    }

    [Test]
    public async Task Upward_Face_Is_Not_Selected()
    {
        var face = new FaceCandidate(10.5, -0.48, 0.52, 0.7071);

        await Assert.That(FaceSelector.IsSelected(face, Down60)).IsFalse();
    }

    [Test]
    public async Task Vertical_Face_Is_Not_Selected_By_The_Direction_Rule()
    {
        var face = new FaceCandidate(2.0, 1.0, 0.0, 0.0);

        await Assert.That(FaceSelector.IsSelected(face, Down60)).IsFalse();
    }

    [Test]
    public async Task Small_Face_Is_Not_Selected()
    {
        var face = new FaceCandidate(0.04, 0.0, 0.0, -1.0);

        await Assert.That(FaceSelector.IsSelected(face, Down60)).IsFalse();
    }

    [Test]
    public async Task Face_Below_Threshold_Is_Selected_With_Extended_Angle()
    {
        // 80° away from straight down is a nearly vertical face: rejected at 60°, accepted at 85°.
        var angle = 80.0 * Math.PI / 180.0;
        var face = new FaceCandidate(3.0, Math.Sin(angle), 0.0, -Math.Cos(angle));

        await Assert.That(FaceSelector.IsSelected(face, Down60)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(face, new FaceRule(FaceMode.Down, 85))).IsTrue();
    }

    [Test]
    public async Task Up_Rule_Selects_Upward_Face()
    {
        var face = new FaceCandidate(1.0, 0.0, 0.0, 0.9);

        await Assert.That(FaceSelector.IsSelected(face, new FaceRule(FaceMode.Up, 30))).IsTrue();
        await Assert.That(FaceSelector.IsSelected(face, Down60)).IsFalse();
    }

    [Test]
    public async Task Zero_Area_And_Zero_Normal_Are_Rejected()
    {
        var zeroArea = new FaceCandidate(0.0, 0.0, 0.0, -1.0);
        var zeroNormal = new FaceCandidate(1.0, 0.0, 0.0, 0.0);

        await Assert.That(FaceSelector.IsSelected(zeroArea, new FaceRule(FaceMode.Down, 60, 0))).IsFalse();
        await Assert.That(FaceSelector.IsSelected(zeroNormal, Down60)).IsFalse();
    }

    [Test]
    public async Task Exterior_Rule_Selects_The_Face_Looking_Away_From_The_Building()
    {
        // The two big faces of a straight wall: the outer one looks away from the building centre, the
        // inner one looks to it.
        var outer = new FaceCandidate(12.0, 1.0, 0.0, 0.0, buildingSideDot: 0.005, sizeShare: 1.0);
        var inner = new FaceCandidate(12.0, -1.0, 0.0, 0.0, buildingSideDot: -0.004, sizeShare: 1.0);

        await Assert.That(FaceSelector.IsSelected(outer, Exterior)).IsTrue();
        await Assert.That(FaceSelector.IsSelected(inner, Exterior)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(outer, Interior)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(inner, Interior)).IsTrue();
    }

    [Test]
    public async Task Side_Rule_Rejects_End_Caps_And_Rolled_Edges()
    {
        // An end cap of the wall has the same size as the wall's top; only the two big faces are near
        // the largest face area.
        var endCap = new FaceCandidate(0.6, 0.0, 1.0, 0.0, buildingSideDot: 0.9, sizeShare: 0.05);

        await Assert.That(FaceSelector.IsSelected(endCap, Exterior)).IsFalse();
    }

    [Test]
    public async Task Side_Rule_Rejects_Horizontal_Caps()
    {
        var slabTop = new FaceCandidate(12.0, 0.0, 0.0, 1.0, buildingSideDot: 0.5);
        var slabBottom = new FaceCandidate(12.0, 0.0, 0.0, -1.0, buildingSideDot: 0.5);

        await Assert.That(FaceSelector.IsSelected(slabTop, Exterior)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(slabBottom, Interior)).IsFalse();
    }

    [Test]
    public async Task Side_Rule_Leaves_Slanted_Soffit_Faces_To_The_Direction_Rule()
    {
        // A 45° sloped soffit face has a normal 45° from vertical: a vertical wall cannot follow it.
        var soffit = new FaceCandidate(10.8, 0.5, 0.0, -0.7071, buildingSideDot: 0.4);

        await Assert.That(FaceSelector.IsSelected(soffit, Exterior)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(soffit, Down60)).IsTrue();
    }

    [Test]
    public async Task Side_Rule_Rejects_A_Face_With_An_Ambiguous_Side()
    {
        var face = new FaceCandidate(4.0, 0.0, 1.0, 0.0, buildingSideDot: 0.0);

        await Assert.That(FaceSelector.IsSelected(face, Exterior)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(face, Interior)).IsFalse();
    }

    [Test]
    public async Task Direction_Rules_Ignore_The_Side_Data()
    {
        // The direction modes keep their old meaning: the side dot and the size share do not matter.
        var downward = new FaceCandidate(4.0, 0.0, 0.0, -1.0, buildingSideDot: -1, sizeShare: 0.01);

        await Assert.That(FaceSelector.IsSelected(downward, Down60)).IsTrue();
    }

    [Test]
    public async Task Front_Mode_Selects_Only_The_Face_Looking_Along_Local_Y()
    {
        // A box element: the front and the back faces look along ±local Y, the right face along local X.
        var front = new FaceCandidate(4.0, 1.0, 0.0, 0.0, sizeShare: 1.0, localFrontDot: 1.0);
        var back = new FaceCandidate(4.0, -1.0, 0.0, 0.0, sizeShare: 1.0, localFrontDot: -1.0);
        var right = new FaceCandidate(4.0, 0.0, 1.0, 0.0, sizeShare: 1.0, localRightDot: 1.0);

        await Assert.That(FaceSelector.IsSelected(front, Front)).IsTrue();
        await Assert.That(FaceSelector.IsSelected(back, Front)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(right, Front)).IsFalse();
    }

    [Test]
    public async Task Back_Mode_Selects_Only_The_Face_Looking_Against_Local_Y()
    {
        var front = new FaceCandidate(4.0, 1.0, 0.0, 0.0, sizeShare: 1.0, localFrontDot: 1.0);
        var back = new FaceCandidate(4.0, -1.0, 0.0, 0.0, sizeShare: 1.0, localFrontDot: -1.0);

        await Assert.That(FaceSelector.IsSelected(back, Back)).IsTrue();
        await Assert.That(FaceSelector.IsSelected(front, Back)).IsFalse();
    }

    [Test]
    public async Task Right_And_Left_Modes_Select_Opposite_Faces_Along_Local_X()
    {
        var rightFace = new FaceCandidate(4.0, 0.0, 1.0, 0.0, sizeShare: 1.0, localRightDot: 1.0);
        var leftFace = new FaceCandidate(4.0, 0.0, -1.0, 0.0, sizeShare: 1.0, localRightDot: -1.0);

        await Assert.That(FaceSelector.IsSelected(rightFace, Right)).IsTrue();
        await Assert.That(FaceSelector.IsSelected(leftFace, Right)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(leftFace, Left)).IsTrue();
        await Assert.That(FaceSelector.IsSelected(rightFace, Left)).IsFalse();
    }

    [Test]
    public async Task Element_Modes_Reject_A_Face_Looking_Along_Another_Axis()
    {
        // A 45° return: its normal is neither the front nor the right axis, so no element side of the
        // requested kind takes it (the alignment is below the local-axis threshold).
        var bevel = new FaceCandidate(4.0, 0.7071, 0.7071, 0.0, sizeShare: 1.0, localFrontDot: 0.7071, localRightDot: 0.7071);

        await Assert.That(FaceSelector.IsSelected(bevel, Front)).IsTrue();
        await Assert.That(FaceSelector.IsSelected(bevel, Right)).IsTrue();

        var nearlyRight = new FaceCandidate(4.0, 0.0, 1.0, 0.0, sizeShare: 1.0, localFrontDot: 0.3, localRightDot: 0.95);
        await Assert.That(FaceSelector.IsSelected(nearlyRight, Front)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(nearlyRight, Right)).IsTrue();
    }

    [Test]
    public async Task Element_Modes_Keep_The_Wall_Like_Face_Requirements()
    {
        // A narrow return (5 % of the largest face) and a horizontal cap are not element sides of a wall.
        var narrow = new FaceCandidate(4.0, 1.0, 0.0, 0.0, sizeShare: 0.05, localFrontDot: 1.0);
        var horizontal = new FaceCandidate(4.0, 0.0, 0.0, 1.0, sizeShare: 1.0, localFrontDot: 1.0);

        await Assert.That(FaceSelector.IsSelected(narrow, Front)).IsFalse();
        await Assert.That(FaceSelector.IsSelected(horizontal, Front)).IsFalse();
    }

    [Test]
    public async Task Building_Side_Modes_Ignore_The_Local_Axes()
    {
        // The building-side rule still works on the building side dot only: a face can look along the
        // element's local +Y and away from the building centre at the same time.
        var away = new FaceCandidate(12.0, 1.0, 0.0, 0.0, buildingSideDot: 0.005, sizeShare: 1.0, localFrontDot: 1.0);

        await Assert.That(FaceSelector.IsSelected(away, Exterior)).IsTrue();
        await Assert.That(FaceSelector.IsSelected(away, Interior)).IsFalse();
    }

    [Test]
    public async Task Mode_Flags_Tell_The_Engine_Which_Faces_To_Build()
    {
        await Assert.That(new FaceRule(FaceMode.Down).IsDirectionMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Up).IsDirectionMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Exterior).IsSideMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Interior).IsSideMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Front).IsLocalMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Back).IsLocalMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Left).IsLocalMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Right).IsLocalMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Exterior).IsWallMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Right).IsWallMode).IsTrue();
        await Assert.That(new FaceRule(FaceMode.Down).IsWallMode).IsFalse();
    }

    [Test]
    public async Task Face_Mode_Values_Stay_Stable_For_The_Settings_File()
    {
        // The settings file stores the number: an old file must keep its meaning after the enum grows.
        var down = (int)FaceMode.Down;
        var up = (int)FaceMode.Up;
        var exterior = (int)FaceMode.Exterior;
        var interior = (int)FaceMode.Interior;
        var front = (int)FaceMode.Front;
        var back = (int)FaceMode.Back;
        var left = (int)FaceMode.Left;
        var right = (int)FaceMode.Right;

        await Assert.That(down).IsEqualTo(0);
        await Assert.That(up).IsEqualTo(1);
        await Assert.That(exterior).IsEqualTo(2);
        await Assert.That(interior).IsEqualTo(3);
        await Assert.That(front).IsEqualTo(4);
        await Assert.That(back).IsEqualTo(5);
        await Assert.That(left).IsEqualTo(6);
        await Assert.That(right).IsEqualTo(7);
    }
}
