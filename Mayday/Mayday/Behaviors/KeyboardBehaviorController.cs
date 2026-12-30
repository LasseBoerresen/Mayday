using Generic.Terminals;
using LanguageExt;
using Mayday.Behaviors.Internal;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using RobotDomain.Geometry;
using RobotDomain.Time;
using UnitsNet;
using UnitsNet.Units;

namespace Mayday.Behaviors;

/// <summary>
/// Lets a person drive Mayday live from a keyboard: walk, turn, move the body over its feet, change the stance width, sit
/// down and stand up. Each key press changes the motion one step, and Mayday keeps that motion until the next press: it
/// walks on after the key is released, because a terminal does not report releases, and until told to stop.
/// </summary>
/// <param name="motionPlanner">Moves the robot; the behavior only decides its goal.</param>
/// <param name="keyboard">The keys that drive.</param>
/// <param name="screen">Where the keys, the motion asked for and the motion Mayday makes are shown.</param>
/// <param name="ct">The robot's token.</param>
/// <param name="timeProvider">The clock that paces the key reading.</param>
/// <param name="fatalErrorHandler">Receives an error that ends the behavior, such as an unreadable keyboard.</param>
public class KeyboardBehaviorController(
    MaydayMotionPlanner motionPlanner,
    Keyboard keyboard,
    Screen screen,
    CancellationToken ct,
    TimeProvider timeProvider,
    FatalErrorHandler fatalErrorHandler)
    : BehaviorController
{
    /// <summary>
    /// How often the keys are read and the goal is set again, well within the planner's goal timeout of 0.5 s, so a
    /// program that hangs stops walking.
    /// </summary>
    public static readonly TimeSpan RenewalInterval = TimeSpan.FromSeconds(0.1);

    /// <summary>The key that sits Mayday down and ends the behavior.</summary>
    public const ConsoleKey QuitKey = ConsoleKey.Escape;

    readonly PlannerGoalLoop _loop = new(motionPlanner, ct, timeProvider, fatalErrorHandler);

    // The speed shown is the mean over this many renewals, a second: Mayday slows down and speeds up within each step.
    const int RenewalsShown = 10;
    readonly Queue<Twist> _latestTwists = new();

    Motion _motion = Motion.StandingStill;
    bool _isQuitting;
    bool _hasSatDown;

    /// <summary>
    /// Blocks while the behavior runs: starts the planner and stands up, from sitting, from legs in the air or already
    /// standing. Every <see cref="RenewalInterval"/> it reads the keys pressed since, shows the motion they lead to
    /// beside the one Mayday makes, and sets it as the planner's goal, due at once, so the planner goes there as fast as
    /// it may. After <see cref="QuitKey"/> it ignores the keys, sits down, waits until the planner is idle, and returns.
    /// It also returns, where the robot is, once stopped or <c>ct</c> is cancelled.
    /// </summary>
    public Unit Start()
    {
        _loop.Run(NextGoal, RenewalInterval);
        return Unit.Default;
    }

    /// <summary>
    /// Clears the planner's goal, so Mayday stops walking and keeps its height, and completes once the planner is idle or
    /// when <paramref name="deadline"/> is cancelled, whichever comes first. It does not sit down, which would take
    /// longer than a stop may, and does not wait for <see cref="Start"/>, which returns up to one
    /// <see cref="RenewalInterval"/> later.
    /// </summary>
    public Task StopAsync(CancellationToken deadline) => _loop.StopAsync(deadline);

    // What the keys ask for, or none once Mayday has sat down to quit.
    Option<Timed<Motion>> NextGoal()
    {
        FollowKeys();
        ShowMotion();

        _hasSatDown |= _isQuitting && motionPlanner.Status.HasReachedHeightOf(Motion.Sitting);
        if (!_hasSatDown)
            return timeProvider.ScheduleIn(_motion, TimeSpan.Zero);

        if (motionPlanner.Status.IsIdle)
            _loop.End();

        return Option<Timed<Motion>>.None;
    }

    void FollowKeys()
    {
        for (var key = keyboard.ReadKey(); key.IsSome; key = keyboard.ReadKey())
            key.IfSome(Follow);
    }

    void Follow(ConsoleKey key)
    {
        if (_isQuitting)
            return;

        if (key == QuitKey)
        {
            _isQuitting = true;
            _motion = Motion.Sitting;
            return;
        }

        KeyboardMotion.Press(key, _motion).IfSome(motion => _motion = motion);
    }

    void ShowMotion()
    {
        var status = motionPlanner.Status;
        _latestTwists.Enqueue(status.AchievedTwist);
        if (_latestTwists.Count > RenewalsShown)
            _latestTwists.Dequeue();

        var heading = _isQuitting
            ? "Sitting down, then quitting."
            : "Each press changes the motion one step. Mayday keeps moving until told to stop.";
        screen.Show(KeyboardPanel.Draw(heading, _motion, MeanOf(_latestTwists), status.AppliedLean));
    }

    // Of what a planner's twist has: walking and turning.
    static Twist MeanOf(IReadOnlyCollection<Twist> twists) =>
        new(
            XyzSpeed.Zero with
            {
                X = twists.Select(t => t.Xyz.X).Average(SpeedUnit.MeterPerSecond),
                Y = twists.Select(t => t.Xyz.Y).Average(SpeedUnit.MeterPerSecond),
            },
            RpySpeed.Zero with
            {
                Y = twists.Select(t => t.Rpy.Y).Average(RotationalSpeedUnit.RevolutionPerSecond),
            });
}
