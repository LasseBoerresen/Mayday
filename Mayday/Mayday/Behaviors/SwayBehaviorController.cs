using LanguageExt;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using RobotDomain.Time;
using UnitsNet;
using Duration = UnitsNet.Duration;

namespace Mayday.Behaviors;

public class SwayBehaviorController(
    MaydayMotionPlanner motionPlanner,
    MaydayDirectMotionCommander directMotionCommander,
    CancellationToken ct,
    TimeProvider timeProvider,
    FatalErrorHandler fatalErrorHandler) 
    : BehaviorController
{
    readonly Duration TimeStep = Duration.FromSeconds(2.0);
    readonly Random _random = new();

    // Ends the sway loop on a graceful stop, while the planner keeps the robot's shared token until the hard cancel.
    readonly CancellationTokenSource _loopCancelTokenSource = CancellationTokenSource.CreateLinkedTokenSource(ct);

    // Guards _stopRequested and the goal the loop sets, so no goal is set after a stop has cleared it.
    readonly Lock _stopLock = new();
    bool _stopRequested;
    
    /// <summary>
    /// Blocks while the behavior runs: wakes up into a wide stance, starts the planner, then sets a new lean goal
    /// every 2 s until stopped or <c>ct</c> is cancelled. A stop requested during wake-up returns right after it,
    /// without starting the planner.
    /// </summary>
    public Unit Start()
    {
        WakeUp();

        lock (_stopLock)
        {
            if (_stopRequested)
                return Unit.Default;
        }

        motionPlanner.Start(ct);
        
        PeriodicScheduler periodicScheduler = new(timeProvider, fatalErrorHandler);
        periodicScheduler.Run(SwayOnce, TimeStep , _loopCancelTokenSource.Token); 
        
        return Unit.Default;
    }

    /// <summary>
    /// Clears the planner's goal, so no further lean is planned, and ends the sway loop. Completes at once, before
    /// <see cref="Start"/> returns, which takes up to one 2 s period more. The planner keeps running until the robot
    /// cancels <c>ct</c>.
    /// </summary>
    public Task StopAsync(CancellationToken deadline)
    {
        lock (_stopLock)
        {
            _stopRequested = true;
            motionPlanner.Goal = Option<Timed<Motion>>.None;
        }

        _loopCancelTokenSource.Cancel();

        return Task.CompletedTask;
    }

    void WakeUp()
    {
        // TODO change to setting a movement goal instead of manipulating
        //  joints directly. This is a better use of the robot structure
        //  abstraction  
        var timeStep = TimeSpan.FromSeconds(1.0);
        directMotionCommander.SetPosture(timeProvider.ScheduleIn(MaydayLegPosture.Sitting, timeStep));
        Thread.Sleep(timeStep);
        
        directMotionCommander.SetPosture(timeProvider.ScheduleIn(MaydayLegPosture.StandingWide, timeStep));
        Thread.Sleep(timeStep);
    }

    /// <summary>
    /// Sets a new goal: a random lean anywhere within the measured reach budget, reached at the end of this period,
    /// when the next goal is set.
    /// </summary>
    void SwayOnce()
    {
        lock (_stopLock)
        {
            if (!_stopRequested)
                motionPlanner.Goal = CreateNewGoal();
        }
    }

    Timed<Motion> CreateNewGoal()
    {
        // Arriving at the end of the period, rather than early in it, spreads each move over the whole period, so the
        // body keeps moving instead of jumping and waiting.
        var goalTimed = timeProvider.ScheduleIn(CreateRandomGoalWithinTheBudget(), TimeStep);
        
        Console.WriteLine(
            $"Goal lean: {goalTimed.Target.Lean.Xyz}, rotation {goalTimed.Target.Lean.Q.Angle.Revolutions:F3} rev");
        return goalTimed;
    }

    Motion CreateRandomGoalWithinTheBudget()
    {
        return GetPreviousGoal() with { Lean = SwayStep.RandomTarget(_random, ReachBudget.Measured) };
    }

    Motion GetPreviousGoal()
    {
        // If there somehow is no previous movement, simply set it to centered as a starting point.
        var previousGoal = motionPlanner.Goal
            .Map(timedMotion => timedMotion.Target)
            .IfNone(Motion.StandingStill);
    
        return previousGoal;
    }
}
