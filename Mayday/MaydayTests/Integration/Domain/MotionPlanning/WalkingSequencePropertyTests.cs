using JetBrains.Annotations;
using Mayday.Domain.MotionPlanning;
using MaydayTests.Integration.Domain.MotionPlanning.Base;
using RobotDomain.Geometry;
using UnitsNet;
using Xunit;
using Xunit.Abstractions;
using Length = UnitsNet.Length;

namespace MaydayTests.Integration.Domain.MotionPlanning;

/// <summary>
/// Walks the sequence of <see cref="WalkingManualTests"/> on echo joints, tick by tick under a fake clock, and checks
/// that it keeps the properties of every walk (<see cref="EchoWalk"/>) and each move goes its expected way.
/// </summary>
[TestSubject(typeof(TrackingMaydayMotionPlanner))]
public class WalkingSequencePropertyTests(ITestOutputHelper output)
{
    // The manual walking sequence: the share of each move's expected move and turn its pose change may miss by, and
    // the floors for a move expected not to move or turn. The walk to the left goes 0.271 m against a nominal
    // 0.300 m, slowed by the body-speed limit, so a change that shortens the walk further turns this red on purpose.
    const double ChangeTolerance = 0.1;
    static readonly Length LeastAllowedMoveError = Length.FromMeters(0.001);
    static readonly Angle LeastAllowedTurnError = Angle.FromRevolutions(0.001);

    [Fact]
    public void GivenSittingRobot_WhenWalkingTheManualWalkingSequence_ThenEveryPropertyHoldsAndEachMoveGoesItsExpectedWay()
    {
        // Given
        // The manual test's stand-up: sitting, every tip in the air over its footprint, then the planner raises the
        // body.
        var walk = new EchoWalk(standingUp: true);
        List<(WalkingMove Move, Transform Change, EchoWalk.Observation Settled)> walked = [];

        // When
        foreach (var move in WalkingSequence.Moves)
        {
            var before = walk.Planner.Status.Pose;
            walk.Ticks.WalkFor(move.Motion, WalkingSequence.MoveDuration, walk.Observe);
            walk.Ticks.WalkFor(move.Settled, WalkingSequence.SettleDuration, walk.Observe);
            walked.Add((move, walk.Planner.Status.Pose - before, walk.Observations[^1]));
        }

        // Then
        foreach (var (move, change, _) in walked)
            output.WriteLine(
                $"{move}: moved {change.Xyz} m, turned {EchoWalk.YawOf(change).Revolutions:F4} rev; expected "
                + $"{move.ExpectedChange.Xyz} m, {EchoWalk.YawOf(move.ExpectedChange).Revolutions:F4} rev.");
        walk.AssertEveryTickProperty("manual walking sequence");
        foreach (var (move, change, settled) in walked)
        {
            AssertChangeIsNear(move, change);
            walk.AssertFeetHome(move.Id, settled, move.Motion.StanceRadius);
        }
    }

    // Each move's pose change lies within a share of its expected move and turn; the floors stand for a move expected
    // not to move or turn at all.
    static void AssertChangeIsNear(WalkingMove move, Transform change)
    {
        var expected = move.ExpectedChange;
        var moveError = (change.Xyz - expected.Xyz).Length;
        var allowedMoveError = Length.FromMeters(Math.Max(
            ChangeTolerance * expected.Xyz.Length.Meters, LeastAllowedMoveError.Meters));
        Assert.True(
            moveError <= allowedMoveError,
            $"{move.Id}: moved {change.Xyz} m, {moveError.Meters:F4} m from the expected {expected.Xyz} m.");

        var turnError = (change - expected).Q.Angle;
        var allowedTurnError = Angle.FromRevolutions(Math.Max(
            ChangeTolerance * expected.Q.Angle.Revolutions, LeastAllowedTurnError.Revolutions));
        Assert.True(
            turnError <= allowedTurnError,
            $"{move.Id}: turned {EchoWalk.YawOf(change).Revolutions:F4} rev, {turnError.Revolutions:F4} rev from the expected "
            + $"{EchoWalk.YawOf(expected).Revolutions:F4} rev.");
    }
}
