using LanguageExt;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using RobotDomain.Behavior;
using RobotDomain.Geometry;
using RobotDomain.Time;
using Length = UnitsNet.Length;

namespace Mayday.Behaviors;

public class BabyLegsBehaviorController(
    MaydayDirectMotionCommander directMotionCommander,
    CancellationTokenSource cancelTokenSource,
    TimeProvider timeProvider) : BehaviorController
{
    // Ends the kick loop on a graceful stop or when the robot cancels cancelTokenSource.
    readonly CancellationTokenSource _loopCancelTokenSource =
        CancellationTokenSource.CreateLinkedTokenSource(cancelTokenSource.Token);

    readonly TaskCompletionSource _loopEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    volatile bool _started;

    /// <summary>
    /// Blocks while the behavior runs: sets a neutral posture, then kicks every tip by a random amount of up to 2 cm,
    /// over and over, until stopped or <c>cancelTokenSource</c> is cancelled.
    /// </summary>
    public Unit Start()
    {
        _started = true;
        try
        {
            KickUntilStopped();
        }
        finally
        {
            _loopEnded.TrySetResult();
        }

        return Unit.Default;
    }

    void KickUntilStopped()
    {
        var initTimeStep = TimeSpan.FromSeconds(1.0);
        
        directMotionCommander.SetPosture(timeProvider.ScheduleIn(MaydayLegPosture.Neutral, initTimeStep));
        Task.Delay(initTimeStep, timeProvider).GetAwaiter().GetResult();
    
        var kickSize = Length.FromMeters(0.02);

        var timeStep = TimeSpan.FromSeconds(0.0);
        while (!_loopCancelTokenSource.Token.IsCancellationRequested)
        {
            Kick(timeProvider.ScheduleIn(kickSize, timeStep));
            Thread.Sleep(timeStep);
        }
    }

    /// <summary>
    /// Ends the kick loop after the current kick and completes when <see cref="Start"/> has returned or at the
    /// deadline. Before <see cref="Start"/>, completes at once.
    /// </summary>
    public async Task StopAsync(CancellationToken deadline)
    {
        _loopCancelTokenSource.Cancel();
        if (!_started)
            return;

        try
        {
            await _loopEnded.Task.WaitAsync(deadline);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            // The deadline passed first; the contract completes without failing.
        }
    }
    
    void Kick(Timed<Length> kickSizeTimed)
    {
        var tipDeltas = kickSizeTimed.Map(ks 
            => new MaydayStructureSet<Xyz>(
                Xyz.Random() * ks.Meters,
                Xyz.Random() * ks.Meters,
                Xyz.Random() * ks.Meters,
                Xyz.Random() * ks.Meters,
                Xyz.Random() * ks.Meters,
                Xyz.Random() * ks.Meters));
            
        directMotionCommander.MoveTipPositions(tipDeltas);
    }
}