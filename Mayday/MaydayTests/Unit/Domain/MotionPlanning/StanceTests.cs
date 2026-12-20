using Mayday.Domain;
using Mayday.Domain.Components;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;
using static Mayday.Domain.MaydayLegId;
using TestSupport;

namespace MaydayTests.Unit.Domain.MotionPlanning;

public class StanceTests
{
    static readonly Length StanceRadius = Length.FromMeters(0.15);
    static readonly Length GroundClearance = Length.FromMeters(0.1);

    // Pure geometry, so no need for the loose tolerance used for actuated poses.
    static readonly Length Precision = Length.FromMillimeters(0.1);

    static Motion MotionWith(Transform lean) =>
        new(Twist.Zero, lean, StanceRadius);

    static Motion StandingStill =>
        MotionWith(Transform.FromXyz(Xyz.Zero with { Z = GroundClearance }));

    public static TheoryData<LegInput> DataForEachLeg =>
        new()
        {
            new(Id: "LeftFront", LegId: LeftFront),
            new(Id: "LeftCenter", LegId: LeftCenter),
            new(Id: "LeftBack", LegId: LeftBack),
            new(Id: "RightFront", LegId: RightFront),
            new(Id: "RightCenter", LegId: RightCenter),
            new(Id: "RightBack", LegId: RightBack),
        };

    // The footprints' layout, in metres: each leg's coverage centre on the default posture map
    // (knowledge/findings/leg-step-room.md). Written out here, not read from Stance, so a wrong table there fails.
    static readonly (MaydayLegId LegId, Xyz Footprint)[] TableFootprints =
    [
        (LeftFront, new Xyz(0.195, 0.185, 0)), (LeftCenter, new Xyz(0, 0.265, 0)),
        (LeftBack, new Xyz(-0.195, 0.185, 0)), (RightFront, new Xyz(0.195, -0.185, 0)),
        (RightCenter, new Xyz(0, -0.265, 0)), (RightBack, new Xyz(-0.195, -0.185, 0)),
    ];

    // The mean distance of the table's footprints from the thorax origin: about 0.2675 m.
    static readonly Length TableMeanDistance = Length.FromMeters(
        TableFootprints.Average(f => f.Footprint.Length.Meters));

    static TheoryData<FootprintInput> TableFootprintsScaledTo(Length width)
    {
        var scale = width / TableMeanDistance;
        var data = new TheoryData<FootprintInput>();
        foreach (var (legId, footprint) in TableFootprints)
            data.Add(new(
                Id: legId.ToString(),
                LegId: legId,
                ExpectedFootprint: footprint * scale));

        return data;
    }

    // Written out, not read from Stance, so a changed default width fails.
    static readonly Length DefaultWidth = Length.FromMeters(0.215);

    public static TheoryData<FootprintInput> DataFor_GivenDefaultWidth_WhenGetFootprints_ThenAreTheTableScaledTo0_215Meters() =>
        TableFootprintsScaledTo(DefaultWidth);

    public static TheoryData<FootprintInput> DataFor_GivenScaledWidth_WhenGetFootprints_ThenAreTheTableScaledAboutTheOrigin() =>
        TableFootprintsScaledTo(StanceRadius);

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenStanceRadius_WhenGetFootprint_ThenIsOnGroundPlane(LegInput input)
    {
        var footprint = Stance.GetFootprintInGroundFrameFor(input.LegId, StanceRadius);

        TestObjectFactory.AssertLengthEqual(
            input.Id, Length.Zero, footprint.Z, Precision);
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenDefaultWidth_WhenGetFootprints_ThenAreTheTableScaledTo0_215Meters))]
    public void GivenDefaultWidth_WhenGetFootprints_ThenAreTheTableScaledTo0_215Meters(FootprintInput input)
    {
        // When
        var footprint = Stance.GetFootprintInGroundFrameFor(input.LegId, Stance.DefaultStanceRadius);

        // Then
        TestObjectFactory.AssertXyzEqual(input.Id, input.ExpectedFootprint, footprint, Precision);
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenScaledWidth_WhenGetFootprints_ThenAreTheTableScaledAboutTheOrigin))]
    public void GivenScaledWidth_WhenGetFootprints_ThenAreTheTableScaledAboutTheOrigin(FootprintInput input)
    {
        // When
        var footprint = Stance.GetFootprintInGroundFrameFor(input.LegId, StanceRadius);

        // Then
        TestObjectFactory.AssertXyzEqual(input.Id, input.ExpectedFootprint, footprint, Precision);
    }

    [Theory]
    [InlineData(0.15)]
    [InlineData(0.22)]
    [InlineData(0.3)]
    public void GivenAnyWidth_WhenGetFootprints_ThenMeanDistanceIsStanceRadius(double widthMeters)
    {
        // Given
        var width = Length.FromMeters(widthMeters);

        // When
        var meanDistance = Length.FromMeters(AllLegIds
            .Select(legId => Stance.GetFootprintInGroundFrameFor(legId, width).Length.Meters)
            .Average());

        // Then
        TestObjectFactory.AssertLengthEqual(
            $"width {width.Centimeters} cm", width, meanDistance, Length.FromMicrometers(1));
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenDefaultWidth_WhenGetFootprints_ThenAreTheTableScaledTo0_215Meters))]
    public void GivenMountMovedFurtherFromOrigin_WhenGetFootprint_ThenFootprintIsUnchanged(FootprintInput input)
    {
        // Given
        // The footprints are fixed in the thorax frame, not placed relative to the mounts, so they must not drift
        // when the mount geometry is re-measured. Deriving the stance from the mounts is what made the real robot
        // stand at 22 cm when 15 cm was asked for.
        var mountDistanceFromOrigin = Thorax.TransformFor(input.LegId).Xyz.Length;
        Assert.True(
            mountDistanceFromOrigin > Length.Zero,
            $"{input.LegId} mount is expected to be offset from the origin");

        // When
        var footprint = Stance.GetFootprintInGroundFrameFor(input.LegId, Stance.DefaultStanceRadius);

        // Then
        TestObjectFactory.AssertXyzEqual(input.Id, input.ExpectedFootprint, footprint, Precision);
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenScaledWidth_WhenGetFootprints_ThenAreTheTableScaledAboutTheOrigin))]
    public void GivenScaledWidth_WhenGetTipPositions_ThenTipsStandOnTheScaledTable(FootprintInput input)
    {
        // When
        // StandingStill uses StanceRadius, not the default width, so the tips must follow the motion's width.
        var tips = Stance.GetTipPositionsInThoraxFrameFor(StandingStill);

        // Then
        TestObjectFactory.AssertXyzEqual(
            input.Id, input.ExpectedFootprint with { Z = -GroundClearance }, tips[input.LegId], Precision);
    }

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenStandingStill_WhenGetTipPositions_ThenAllTipsAreGroundClearanceBelowThorax(LegInput input)
    {
        var tipPositions = Stance.GetTipPositionsInThoraxFrameFor(StandingStill);

        TestObjectFactory.AssertLengthEqual(
            input.Id, -GroundClearance, tipPositions[input.LegId].Z, Precision);
    }

    [Fact]
    public void GivenStandingStill_WhenGetTipPositions_ThenTipsAreSymmetricAroundThorax()
    {
        var tipPositions = Stance.GetTipPositionsInThoraxFrameFor(StandingStill);

        var mean = tipPositions.Mean();

        TestObjectFactory.AssertXyzEqual(
            "symmetry",
            Xyz.Zero with { Z = -GroundClearance },
            mean, Precision);
    }

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenLeanForward1cm_WhenGetTipPositions_ThenAllTipsMoveBackward1cm(LegInput input)
    {
        var offsetX = Length.FromCentimeters(1);

        var standingTips = Stance.GetTipPositionsInThoraxFrameFor(StandingStill);

        var leanedForward = MotionWith(
            Transform.FromXyz(new Xyz(offsetX, Length.Zero, GroundClearance)));
        var leanedTips = Stance.GetTipPositionsInThoraxFrameFor(leanedForward);

        TestObjectFactory.AssertXyzEqual(
            input.Id,
            standingTips[input.LegId] with { X = standingTips[input.LegId].X - offsetX },
            leanedTips[input.LegId],
            Precision);
    }

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenLeanUp1cm_WhenGetTipPositions_ThenAllTipsMoveDown1cm(LegInput input)
    {
        var offsetZ = Length.FromCentimeters(1);

        var standingTips = Stance.GetTipPositionsInThoraxFrameFor(StandingStill);

        var leanedUp = MotionWith(
            Transform.FromXyz(Xyz.Zero with { Z = GroundClearance + offsetZ }));
        var leanedTips = Stance.GetTipPositionsInThoraxFrameFor(leanedUp);

        TestObjectFactory.AssertXyzEqual(
            input.Id,
            standingTips[input.LegId] with { Z = standingTips[input.LegId].Z - offsetZ },
            leanedTips[input.LegId],
            Precision);
    }

    public static TheoryData<LeanTipInput> DataFor_GivenLean_WhenGetTipPosition_ThenMatchesTrigonometry()
    {
        var cm2 = Length.FromCentimeters(2);
        (string Id, double Roll, double Pitch, double Yaw, Xyz Shift)[] leans =
        [
            ("roll +0.1 rev", 0.1, 0, 0, Xyz.Zero),
            ("roll -0.1 rev", -0.1, 0, 0, Xyz.Zero),
            ("pitch +0.1 rev", 0, 0.1, 0, Xyz.Zero),
            ("pitch -0.1 rev", 0, -0.1, 0, Xyz.Zero),
            ("yaw +0.1 rev", 0, 0, 0.1, Xyz.Zero),
            ("yaw -0.1 rev", 0, 0, -0.1, Xyz.Zero),
            ("roll +0.1 rev pitch +0.1 rev", 0.1, 0.1, 0, Xyz.Zero),
            ("roll +0.1 rev pitch -0.1 rev yaw +0.1 rev", 0.1, -0.1, 0.1, Xyz.Zero),
            ("shift x +2 cm", 0, 0, 0, Xyz.Zero with { X = cm2 }),
            ("shift y +2 cm", 0, 0, 0, Xyz.Zero with { Y = cm2 }),
            ("shift z +2 cm", 0, 0, 0, Xyz.Zero with { Z = cm2 }),
            ("shift x +2 cm and roll +0.1 rev", 0.1, 0, 0, Xyz.Zero with { X = cm2 }),
        ];

        var data = new TheoryData<LeanTipInput>();
        foreach (var lean in leans)
        foreach (var leg in TableFootprints)
            data.Add(new(
                Id: $"{lean.Id}, {leg.LegId}",
                LegId: leg.LegId,
                Rotation: new Rpy(
                    Angle.FromRevolutions(lean.Roll), Angle.FromRevolutions(lean.Pitch), Angle.FromRevolutions(lean.Yaw)),
                Shift: lean.Shift,
                ExpectedTip: TipByTrigonometry(leg.Footprint, lean.Roll, lean.Pitch, lean.Yaw, lean.Shift)));

        return data;
    }

    // The tip of a foot at the given ground point (angles in revolutions), seen from a thorax raised by GroundClearance, shifted by `shift`
    // and rotated by yaw, then pitch, then roll about its own axes (Rpy's order). Written as plain trigonometry,
    // without Transform or Q, so a bug in the rotation code cannot make its own test pass: the vector from the
    // thorax to the foot is undone through yaw, pitch and roll in turn.
    static Xyz TipByTrigonometry(Xyz foot, double roll, double pitch, double yaw, Xyz shift)
    {
        double Rad(double revolutions) => revolutions * 2.0 * Math.PI;
        var h = GroundClearance.Meters;
        var (rollRad, pitchRad, yawRad) = (Rad(roll), Rad(pitch), Rad(yaw));

        // Foot minus thorax position, in the ground frame.
        var x0 = (foot.X - shift.X).Meters;
        var y0 = (foot.Y - shift.Y).Meters;
        var z0 = -h - shift.Z.Meters;

        // Undo yaw about z.
        var x1 = Math.Cos(yawRad) * x0 + Math.Sin(yawRad) * y0;
        var y1 = -Math.Sin(yawRad) * x0 + Math.Cos(yawRad) * y0;
        var z1 = z0;

        // Undo pitch about y.
        var x2 = Math.Cos(pitchRad) * x1 - Math.Sin(pitchRad) * z1;
        var y2 = y1;
        var z2 = Math.Sin(pitchRad) * x1 + Math.Cos(pitchRad) * z1;

        // Undo roll about x.
        var x3 = x2;
        var y3 = Math.Cos(rollRad) * y2 + Math.Sin(rollRad) * z2;
        var z3 = -Math.Sin(rollRad) * y2 + Math.Cos(rollRad) * z2;

        return new Xyz(x3, y3, z3);
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenLean_WhenGetTipPosition_ThenMatchesTrigonometry))]
    public void GivenLean_WhenGetTipPosition_ThenMatchesTrigonometry(LeanTipInput input)
    {
        // Given
        // At the table's own width, so each foot stands on its table footprint.
        var motion = new Motion(
            Twist.Zero,
            new Transform(input.Shift with { Z = GroundClearance + input.Shift.Z }, Q.FromRpy(input.Rotation)),
            TableMeanDistance);

        // When
        var tip = Stance.GetTipPositionInThoraxFrameFor(input.LegId, motion);

        // Then
        TestObjectFactory.AssertXyzEqual(input.Id, input.ExpectedTip, tip, Precision);
    }

    static MaydayStructureSet<Xyz> TipsForRotation(Angle roll, Angle pitch, Angle yaw) =>
        Stance.GetTipPositionsInThoraxFrameFor(MotionWith(new Transform(
            Xyz.Zero with { Z = GroundClearance },
            Q.FromRpy(new Rpy(roll, pitch, yaw)))));

    [Fact]
    public void GivenPositiveRollLean_WhenGetTipPositions_ThenLeftTipIsFurtherBelowThoraxThanRightTip()
    {
        // Given, When
        var tipPositions = TipsForRotation(Angle.FromRevolutions(0.1), Angle.Zero, Angle.Zero);

        // Then
        // Right-hand rule: a positive roll about +x raises the left, meaning positive y, side of
        // the thorax, so the left tip ends up further below it.
        Assert.True(
            tipPositions[LeftCenter].Z < tipPositions[RightCenter].Z,
            TestObjectFactory.TestMessage(
                "roll", tipPositions[LeftCenter], tipPositions[RightCenter]));
    }

    [Fact]
    public void GivenPositivePitchLean_WhenGetTipPositions_ThenFrontTipIsLessFarBelowThoraxThanBackTip()
    {
        // Given, When
        var tipPositions = TipsForRotation(Angle.Zero, Angle.FromRevolutions(0.1), Angle.Zero);

        // Then
        // Right-hand rule: a positive pitch about +y lowers the front, meaning positive x, of the thorax,
        // so the front tip ends up less far below it.
        Assert.True(
            tipPositions[LeftFront].Z > tipPositions[LeftBack].Z,
            TestObjectFactory.TestMessage(
                "pitch", tipPositions[LeftFront], tipPositions[LeftBack]));
    }

    [Fact]
    public void GivenPositiveYawLean_WhenGetTipPositions_ThenLeftCenterTipIsAheadOfThorax()
    {
        // Given, When
        var tipPositions = TipsForRotation(Angle.Zero, Angle.Zero, Angle.FromRevolutions(0.1));

        // Then
        // Right-hand rule: a positive yaw about +z turns the front of the thorax to the left, so the
        // left center foot, which stays put, ends up ahead of the thorax (positive x).
        Assert.True(
            tipPositions[LeftCenter].X > Length.Zero,
            TestObjectFactory.TestMessage("yaw", Xyz.Zero, tipPositions[LeftCenter]));
    }

    [Fact]
    public void GivenSameMotion_WhenGetTipPositionsTwice_ThenResultIsIdentical()
    {
        var first = Stance.GetTipPositionsInThoraxFrameFor(StandingStill);
        var second = Stance.GetTipPositionsInThoraxFrameFor(StandingStill);

        Assert.Equal(first, second);
    }

    public record LegInput(string Id, MaydayLegId LegId);

    public record FootprintInput(string Id, MaydayLegId LegId, Xyz ExpectedFootprint);

    public record LeanTipInput(TestId Id, MaydayLegId LegId, Rpy Rotation, Xyz Shift, Xyz ExpectedTip)
    {
        public override string ToString() => Id;
    }
}
