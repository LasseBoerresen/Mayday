using LanguageExt;
using Mayday.Behaviors.Internal;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using RobotDomain.Geometry;
using RobotDomain.Time;
using UnitsNet;
using Duration = UnitsNet.Duration;
using Length = UnitsNet.Length;

namespace Mayday.Behaviors;

public class SwayBehaviorController(
    MaydayMotionPlanner motionPlanner,
    CancellationToken ct,
    TimeProvider timeProvider,
    FatalErrorHandler fatalErrorHandler) 
    : BehaviorController
{
    readonly Duration TimeStep = Duration.FromSeconds(2.0);
    readonly Random _random = new();
    
    public Unit Start()
    {
        WakeUp();

        motionPlanner.Start(ct);
        
        PeriodicScheduler periodicScheduler = new(timeProvider, fatalErrorHandler);
        periodicScheduler.Run(SwayOnce, TimeStep , ct); 
        
        return Unit.Default;
    }

    void WakeUp()
    {
        // TODO change to setting a movement goal instead of manipulating
        //  joints directly. This is a better use of the robot structure
        //  abstraction  
        var timeStep = TimeSpan.FromSeconds(1.0);
        motionPlanner.SetPosture(timeProvider.ScheduleIn(MaydayLegPosture.Sitting, timeStep));
        Thread.Sleep(timeStep);
        
        motionPlanner.SetPosture(timeProvider.ScheduleIn(MaydayLegPosture.StandingWide, timeStep));
        Thread.Sleep(timeStep);
    }

    /// <summary>
    /// Sway halfway towards the central position plus randomly in any
    /// direction. This should exponentially keep the sway centered but also
    /// momentum-like, because the randomness is added around the last sway.
    /// </summary>
    void SwayOnce()
    {
        motionPlanner.Goal = CreateNewGoal();
    }

    Timed<Motion> CreateNewGoal()
    {
        var goalTimed = timeProvider.ScheduleIn(CreateGoalTowardsCenterWithSway(), TimeStep/10);
        
        Console.WriteLine("Goal lean: " + goalTimed.Target.Lean.Xyz);
        return goalTimed;
    }

    Motion CreateGoalTowardsCenterWithSway()
    {
        return SwayStep.Next(GetPreviousGoal(), SwayAmount());
    }

    Motion GetPreviousGoal()
    {
        // If there somehow is no previous movement, simply set it to centered as a starting point.
        var previousGoal = motionPlanner.Goal
            .Map(timedMotion => timedMotion.Target)
            .IfNone(Motion.StandingStill);
    
        return previousGoal;
    }

    Transform SwayAmount()
    {
        var maxTranslation = Length.FromMeters(0.07);
        var maxRotation = Angle.Zero; //.FromRevolutions(0.125); // TODO Just starting without rotation randomness to keep it simple. Maybe rotation is buggy. 
               
        var swayAmount = SwayStep.RandomAmount(_random, maxTranslation, maxRotation);
        
        // Uncomment to just only having random Z movements or other. 
        // swayAmount = swayAmount with { Xyz = swayAmount.Xyz with { X = Length.Zero, Y = Length.Zero } };
        
        return swayAmount;
    }
}
