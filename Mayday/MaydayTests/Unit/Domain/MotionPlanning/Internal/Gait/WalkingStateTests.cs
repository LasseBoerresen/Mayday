using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(WalkingState))]
public class WalkingStateTests
{
    static readonly MaydayStructureSet<Xyz> Footprints = MaydayStructureSet<Xyz>.FromLegDict(
        MaydayLegId.AllLegIds.ToDictionary(
            l => l, l => Stance.GetFootprintInGroundFrameFor(l, Motion.StandingStill.StanceRadius)));

    static readonly WalkingState Standing = WalkingState.AllGrounded(
        Footprints, MaydayStructureSet<MaydayLegPosture>.FromSingle(MaydayLegPosture.Standing), Motion.StandingStill.Lean);

    [Fact]
    public void GivenPositionsPosturesAndLean_WhenAllGrounded_ThenEveryLegIsGroundedThereAndTheRampIsAtRest()
    {
        // Given
        var lean = Motion.StandingStill.Lean;

        // When
        var state = Standing;

        // Then
        Assert.All(
            MaydayLegId.AllLegIds,
            l => Assert.Equal(new GroundedLeg(Footprints[l], MaydayLegPosture.Standing), state.Legs[l]));
        Assert.True(state.Ramp.IsAtRest);
        Assert.Equal(lean, state.AppliedLean);
    }

    [Fact]
    public void GivenState_WhenWithLeg_ThenReplacesOnlyThatLeg()
    {
        // Given
        var swing = SwingPath.Between(
            Footprints.LF, Footprints.LF + new Xyz(0.06, 0, 0), TimeSpan.FromSeconds(0.4), WalkingParameters.Default);
        var swinging = new SwingingLeg(swing, TimeSpan.FromSeconds(0.1), MaydayLegPosture.Standing);

        // When
        var state = Standing.WithLeg(MaydayLegId.LeftFront, swinging);

        // Then
        Assert.Equal(swinging, state.Legs.LF);
        Assert.All(
            MaydayLegId.AllLegIds.Where(l => l != MaydayLegId.LeftFront),
            l => Assert.Equal(Standing.Legs[l], state.Legs[l]));
        Assert.IsType<GroundedLeg>(Standing.Legs.LF);
    }

    [Fact]
    public void GivenSwingingLeg_WhenRead_ThenItsPositionAndProgressFollowItsSwing()
    {
        // Given
        var swing = SwingPath.Between(
            Footprints.LF, Footprints.LF + new Xyz(0.06, 0, 0), TimeSpan.FromSeconds(0.4), WalkingParameters.Default);

        // When
        var leg = new SwingingLeg(swing, TimeSpan.FromSeconds(0.1), MaydayLegPosture.Standing);

        // Then
        Assert.Equal(swing.PositionAt(TimeSpan.FromSeconds(0.1)), leg.Position);
        Assert.Equal(0.25, leg.Progress, 1e-12);
    }
}
