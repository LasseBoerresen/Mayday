using System.Numerics;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Length = UnitsNet.Length;

namespace MaydayTests.Integration.Domain.MotionPlanning.Base;

/// <summary>
/// The walk of the manual walking test and its echo twin (MAY-121 Step 8): from standing still at the default stance
/// width, walk forward, backward and to the left at 0.03 m/s and turn left in place at 0.02 rev/s, then step out to
/// 1.2 times the default stance width and back in to it. Each move holds its goal for <see cref="MoveDuration"/>,
/// then stands still at its width for <see cref="SettleDuration"/> while the feet settle. Both tests walk it, so a
/// change to one changes both.
/// </summary>
internal static class WalkingSequence
{
    /// <summary>How long each move holds its goal, long enough for the person watching to follow the gait.</summary>
    internal static readonly TimeSpan MoveDuration = TimeSpan.FromSeconds(10);

    /// <summary>How long the body stands still after each move, for the twist to ramp down and the feet to settle.</summary>
    internal static readonly TimeSpan SettleDuration = TimeSpan.FromSeconds(8);

    static readonly Speed WalkSpeed = Speed.FromMetersPerSecond(0.03);
    static readonly RotationalSpeed TurnRate = RotationalSpeed.FromRevolutionsPerSecond(0.02);

    /// <summary>The moves, in the order they are walked.</summary>
    internal static IReadOnlyList<WalkingMove> Moves { get; } =
    [
        Walk("forward", WalkSpeed, Speed.Zero, "walk forward"),
        Walk("backward", -WalkSpeed, Speed.Zero, "walk backward"),
        Walk("sideways", Speed.Zero, WalkSpeed, "walk to its left"),
        Turn("turn in place", TurnRate, "turn left (anticlockwise seen from above) in place"),
        Widen("wider", 1.2, "step its feet outward"),
        Widen("back to default", 1.0, "step its feet back inward"),
    ];

    // Nominally the body moves the twist times the move's duration: the twist ramps up over its first 0.3 s, losing as
    // much as it gains ramping down over the first 0.3 s of the settling. The planner's body-speed limit slows the
    // body while a foot nears the edge of its reach, so on echo at the 0.215 m stance forward, backward and left go
    // 0.281, 0.288 and 0.271 m (mean speed factors 0.938, 0.957 and 0.904).
    static WalkingMove Walk(TestId id, Speed x, Speed y, string description) =>
        new(
            id,
            Motion.StandingStill with { Twist = new Twist(new XyzSpeed(x, y, Speed.Zero), RpySpeed.Zero) },
            Transform.FromXyz(new Xyz(x * MoveDuration, y * MoveDuration, Length.Zero)),
            description);

    static WalkingMove Turn(TestId id, RotationalSpeed yaw, string description) =>
        new(
            id,
            Motion.StandingStill with
            {
                Twist = new Twist(XyzSpeed.Zero, new RpySpeed(RotationalSpeed.Zero, RotationalSpeed.Zero, yaw)),
            },
            Transform.FromQ(Q.FromAxisAngle(Vector3.UnitZ, yaw * MoveDuration)),
            description);

    static WalkingMove Widen(TestId id, double ofDefault, string description) =>
        new(
            id,
            Motion.StandingStill with { StanceRadius = Stance.DefaultStanceRadius * ofDefault },
            Transform.Zero,
            description);
}

/// <summary>
/// One move of <see cref="WalkingSequence"/>: the goal held for its duration, how far the body is expected to move
/// and turn by the end of its settling, relative to where the move began, and what the body does, in words.
/// </summary>
internal sealed record WalkingMove(TestId Id, Motion Motion, Transform ExpectedChange, string Description)
{
    /// <summary>Standing still at the move's stance width, as the body does after it.</summary>
    internal Motion Settled => Motion.StandingStill with { StanceRadius = Motion.StanceRadius };

    public override string ToString() => Id;
}
