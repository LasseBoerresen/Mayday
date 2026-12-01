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

    public static TheoryData<FootprintInput> DataFor_GivenStanceRadius_WhenGetFootprint_ThenLiesAtItsOwnLegsAzimuthOnTheStanceCircle()
    {
        // Expected footprints derived independently from the leg layout: each
        // leg stands at its own azimuth, on a circle of StanceRadius centred on
        // the thorax origin. Deliberately not derived from Thorax.TransformFor,
        // so an error in the mount geometry cannot make this test agree with a
        // matching error in the stance calculation.
        var diagonal = StanceRadius * (Math.Sqrt(2.0) / 2.0);

        return new()
        {
            new(
                Id: "LeftFront",
                LegId: LeftFront,
                ExpectedFootprint: new(diagonal, diagonal, Length.Zero)),
            new(
                Id: "LeftCenter",
                LegId: LeftCenter,
                ExpectedFootprint: new(Length.Zero, StanceRadius, Length.Zero)),
            new(
                Id: "LeftBack",
                LegId: LeftBack,
                ExpectedFootprint: new(-diagonal, diagonal, Length.Zero)),
            new(
                Id: "RightFront",
                LegId: RightFront,
                ExpectedFootprint: new(diagonal, -diagonal, Length.Zero)),
            new(
                Id: "RightCenter",
                LegId: RightCenter,
                ExpectedFootprint: new(Length.Zero, -StanceRadius, Length.Zero)),
            new(
                Id: "RightBack",
                LegId: RightBack,
                ExpectedFootprint: new(-diagonal, -diagonal, Length.Zero)),
        };
    }

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenStanceRadius_WhenGetFootprint_ThenIsOnGroundPlane(LegInput input)
    {
        var footprint = Stance.GetFootprintInGroundFrameFor(input.LegId, StanceRadius);

        TestObjectFactory.AssertLengthEqual(
            input.Id, Length.Zero, footprint.Z, Precision);
    }

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenStanceRadius_WhenGetFootprint_ThenIsThatRadiusFromThoraxOrigin(LegInput input)
    {
        var footprint = Stance.GetFootprintInGroundFrameFor(input.LegId, StanceRadius);

        TestObjectFactory.AssertLengthEqual(
            input.Id, StanceRadius, (footprint - Xyz.Zero).Length, Precision);
    }

    [Theory]
    [MemberData(nameof(DataFor_GivenStanceRadius_WhenGetFootprint_ThenLiesAtItsOwnLegsAzimuthOnTheStanceCircle))]
    public void GivenStanceRadius_WhenGetFootprint_ThenLiesAtItsOwnLegsAzimuthOnTheStanceCircle(FootprintInput input)
    {
        TestObjectFactory.AssertXyzEqual(
            input.Id,
            input.ExpectedFootprint,
            Stance.GetFootprintInGroundFrameFor(input.LegId, StanceRadius),
            Precision);
    }

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenMountMovedFurtherFromOrigin_WhenGetFootprint_ThenStanceRadiusIsUnchanged(LegInput input)
    {
        // The stance radius is measured from the thorax origin, so it must not
        // drift when the mount geometry is re-measured. This is what made the
        // real robot stand at 22cm when 15cm was asked for.
        var mountDistanceFromOrigin = Thorax.TransformFor(input.LegId).Xyz.Length;
        var footprint = Stance.GetFootprintInGroundFrameFor(input.LegId, StanceRadius);

        Assert.True(
            mountDistanceFromOrigin > Length.Zero,
            $"{input.LegId} mount is expected to be offset from the origin");

        TestObjectFactory.AssertLengthEqual(
            input.Id, StanceRadius, footprint.Length, Precision);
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

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenLargerStanceRadius_WhenGetTipPositions_ThenTipsAreThatRadiusFromThoraxOrigin(LegInput input)
    {
        var widerRadius = StanceRadius + Length.FromCentimeters(3);

        var widerMotion = StandingStill with { StanceRadius = widerRadius };
        var widerTips = Stance.GetTipPositionsInThoraxFrameFor(widerMotion);

        var tipXy = widerTips[input.LegId] with { Z = Length.Zero };

        TestObjectFactory.AssertLengthEqual(
            input.Id, widerRadius, tipXy.Length, Precision);
    }

    [Theory]
    [MemberData(nameof(DataForEachLeg))]
    public void GivenStanceRadius_WhenGetFootprints_ThenAllLegsAreEquallyFarFromThoraxOrigin(LegInput input)
    {
        // Center legs are mounted closer to the origin than front and back legs,
        // so adding the radius to the mount offset would make the stance an
        // irregular hexagon rather than a circle.
        var footprint = Stance.GetFootprintInGroundFrameFor(input.LegId, StanceRadius);

        TestObjectFactory.AssertLengthEqual(
            input.Id, StanceRadius, footprint.Length, Precision);
    }

    public static TheoryData<LeanTipInput> DataFor_GivenLean_WhenGetTipPosition_ThenMatchesTrigonometry()
    {
        // Each leg's azimuth on the stance circle, in revolutions, from the leg layout, as in the footprint test above.
        (MaydayLegId LegId, double Azimuth)[] legs =
        [
            (LeftFront, 0.125), (LeftCenter, 0.25), (LeftBack, 0.375),
            (RightFront, -0.125), (RightCenter, -0.25), (RightBack, -0.375),
        ];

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
        foreach (var leg in legs)
            data.Add(new(
                Id: $"{lean.Id}, {leg.LegId}",
                LegId: leg.LegId,
                Rotation: new Rpy(
                    Angle.FromRevolutions(lean.Roll), Angle.FromRevolutions(lean.Pitch), Angle.FromRevolutions(lean.Yaw)),
                Shift: lean.Shift,
                ExpectedTip: TipByTrigonometry(leg.Azimuth, lean.Roll, lean.Pitch, lean.Yaw, lean.Shift)));

        return data;
    }

    // The tip of a foot at the given azimuth (all angles in revolutions), seen from a thorax raised by GroundClearance, shifted by `shift`
    // and rotated by yaw, then pitch, then roll about its own axes (Rpy's order). Written as plain trigonometry,
    // without Transform or Q, so a bug in the rotation code cannot make its own test pass: the vector from the
    // thorax to the foot is undone through yaw, pitch and roll in turn.
    static Xyz TipByTrigonometry(double azimuth, double roll, double pitch, double yaw, Xyz shift)
    {
        double Rad(double revolutions) => revolutions * 2.0 * Math.PI;
        var (r, h) = (StanceRadius.Meters, GroundClearance.Meters);
        var (a, rollRad, pitchRad, yawRad) = (Rad(azimuth), Rad(roll), Rad(pitch), Rad(yaw));

        // Foot minus thorax position, in the ground frame.
        var x0 = r * Math.Cos(a) - shift.X.Meters;
        var y0 = r * Math.Sin(a) - shift.Y.Meters;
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
        var motion = MotionWith(new Transform(
            input.Shift with { Z = GroundClearance + input.Shift.Z },
            Q.FromRpy(input.Rotation)));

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
