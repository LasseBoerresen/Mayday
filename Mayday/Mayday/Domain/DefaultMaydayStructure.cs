using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using Generic;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.Components;
using RobotDomain.Geometry;
using RobotDomain.Geometry.SystemNumerics;
using RobotDomain.Structures;
using RobotDomain.Time;
using UnitsNet;

namespace Mayday.Domain;

// TODO over time, the structure might hold lots of sensors and stuff, so
//  managing legs should maybe be delegated to a "Legs" type. 

public class DefaultMaydayStructure : MaydayStructure
{
    readonly Link _thorax;
    readonly MaydayStructureSet<MaydayLeg> _legs;

    // An echo copy of Mayday that is only ever put in the commanded postures, so the commanded tips come from the
    // same forward kinematics as the measured ones. Built on first use: building it eagerly would recurse, since it
    // is a DefaultMaydayStructure itself. The lock gives the twin's mutable joints one owner at a time.
    readonly Lazy<DefaultMaydayStructure> _commandedTwin = new(MaydayStructureFactory.CreateEcho);
    readonly Lock _commandedTwinLock = new();

    public DefaultMaydayStructure(Link thorax, IDictionary<MaydayLegId, MaydayLeg> legs)
    {
        _thorax = thorax;
        _legs = MaydayStructureSet<MaydayLeg>.FromLegDict(legs);
    }

    public MaydayStructureSet<Xyz> GetPositionsOf(LinkName linkName)
    {
        return _legs.Map(l => GetTransformOf(linkName, l).Xyz);
    }

    public Xyz GetPositionOf(LinkName linkName, MaydayLegId legId)
    {
        return GetTransformOf(linkName, _legs[legId]).Xyz;
    }

    public MaydayStructureSet<Q> GetOrientationsOf(LinkName linkName)
    {
        return _legs.Map(l => GetTransformOf(linkName, l).Q);
    }

    public MaydayStructureSet<Transform> GetTransformsOf(LinkName linkName)
    {
        return _legs.Map(l => GetTransformOf(linkName, l));
    }

    Transform GetTransformOf(LinkName linkName, MaydayLeg leg)
    {
        return _thorax.GetTransformOf(leg.LinkFromName(linkName).Id);
    }

    public void SetPosture(Timed<MaydayStructurePosture> postureTimed)
    {
        _legs.Zip(postureTimed.Map(p => p.ToSet()).Sequence())
            .ForEach(lAndP => lAndP.First.SetPosture(lAndP.Second));
    }

    public MaydayStructureSet<MaydayLegPosture> GetPostures()
    {
        return _legs.Map(l => l.GetPosture());
    }

    public MaydayLegPosture GetPostureOf(MaydayLegId legId)
    {
        return _legs[legId].GetPosture();
    }

    public Timed<MaydayStructureSet<MaydayLegPosture>> GetCommandedPostures()
    {
        var goalPostures = _legs.Map(l => l.GetGoalPosture());

        return new(
            ArrivalTime: goalPostures.Max(p => p.ArrivalTime),
            IssueTime: goalPostures.Max(p => p.IssueTime),
            Target: goalPostures.Map(p => p.Target));
    }

    public Timed<MaydayStructureSet<Xyz>> GetCommandedTipPositions()
    {
        var commandedPostures = GetCommandedPostures();

        lock (_commandedTwinLock)
        {
            var twin = _commandedTwin.Value;
            twin.SetPosture(Timed<MaydayStructurePosture>.Passed(
                MaydayStructurePosture.FromSet(commandedPostures.Target)));

            return commandedPostures.Map(_ => twin.GetPositionsOf(LinkName.Tip));
        }
    }

    public void SetPostureForAllLegs(Timed<MaydayLegPosture> postureTimed)
    {
        _legs.ForEach(l => l.SetPosture(postureTimed));
    }

    /// <summary>
    /// Places every tip at its nominal footprint on flat ground, so the thorax
    /// ends up at the pose given by <see cref="Motion.Lean"/>.
    /// </summary>
    /// <remarks>
    /// This is an absolute, feed forward placement rather than an incremental
    /// correction, so repeating the same
    /// motion is idempotent and cannot accumulate drift. Ground is assumed flat
    /// and defined as z = 0 in the ground frame, which removes the need for
    /// estimating a ground plane and per leg clearances. The goal twist is not
    /// handled here, since moving away from one spot requires stepping.
    /// </remarks>
    public void SetStance(Timed<Motion> motionTimed)
    {
        MoveTipsTo(motionTimed.Map(Stance.GetTipPositionsInThoraxFrameFor));
    }

    public void MoveTipsBy(Timed<MaydayStructureSet<Xyz>> offsetXyzsTimed)
    {
        var tipPositionsCurrent = GetPositionsOf(LinkName.Tip);
        
        var tipPositionsOffsetTimed = offsetXyzsTimed.Map(offsetXyzs => 
            offsetXyzs.CombineWith(tipPositionsCurrent, 
                combiner: (tipPosition, offsetXyz) => tipPosition + offsetXyz));
            
        MoveTipsTo(tipPositionsOffsetTimed);
    }
    
    public void MoveTipsBy(Timed<Xyz> offsetXyzTimed)
    {
        var tipPositionsCurrent = GetPositionsOf(LinkName.Tip);
        
        var tipPositionsOffsetTimed = 
            offsetXyzTimed.Map(offsetXyz => 
            tipPositionsCurrent.Map(tipPosition => 
                tipPosition + offsetXyz));
            
        MoveTipsTo(tipPositionsOffsetTimed);
    }

    public void MoveTipsTo(Timed<MaydayStructureSet<Xyz>> tipPositionsTimed)
    {
        var legByIdAndTipPositionTimed = _legs.ToLegDict()
            .Zip(
                tipPositionsTimed.Sequence(), 
                (legById, tipPositionTimed) => (legById, tipPositionTimed));
                
        legByIdAndTipPositionTimed.ForEach(z => 
            z.legById.Value.MoveTipPositionTo(
                z.tipPositionTimed.Map(
                    tipPos =>  tipPos.ViewedFrom(z.legById.Key))));
    }

    Transform GetTransformOfTipFor(MaydayLeg leg)
    {
        return GetTransformOf(LinkName.Tip, leg);
    }
}
