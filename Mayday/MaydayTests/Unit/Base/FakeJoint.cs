using RobotDomain.Geometry;
using RobotDomain.Structures;
using RobotDomain.Time;
using UnitsNet;

namespace MaydayTests.Unit.Base;

/// <summary>
/// A joint whose measured angle stays at <paramref name="angle"/> whatever goal it is given, like a servo that lags
/// forever. It records the last goal set, which <see cref="State"/> reports as its angle goal.
/// </summary>
public class FakeJoint(Angle angle) 
    : Joint(
        Transform.Zero, 
        RotationDirection.Forward, 
        AttachmentOrder.LinkFirst, 
        ComponentId.New, 
        Link.New(LinkName.Base), 
        Link.New(LinkName.Thorax))
{
    Timed<Angle> _angleGoal = JointState.Zero.AngleGoal;

    public override JointState State => JointState.Zero with { Angle = angle, AngleGoal = _angleGoal };

    public override void SetAngleGoal(Timed<Angle> goal)
    {
        _angleGoal = goal;
    }

    protected override Transform Transform => Transform.Zero;
}