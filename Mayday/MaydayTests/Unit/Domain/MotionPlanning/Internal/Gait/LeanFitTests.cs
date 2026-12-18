using JetBrains.Annotations;
using Mayday.Domain;
using Mayday.Domain.MotionPlanning;
using Mayday.Domain.MotionPlanning.Internal.Gait;
using RobotDomain.Geometry;
using TestSupport;
using UnitsNet;
using Xunit;

namespace MaydayTests.Unit.Domain.MotionPlanning.Internal.Gait;

[TestSubject(typeof(LeanFit))]
public class LeanFitTests
{
    public record TestInput(TestId Id, double HeightCm, double RollRev, double PitchRev)
    {
        public override string ToString() => Id;
    }

    public static TheoryData<TestInput> DataFor_GivenTipsOnAKnownPlane_WhenOf_ThenGivesItsLeanBack() =>
    [
        new(Id: "standing", HeightCm: 8, RollRev: 0, PitchRev: 0),
        new(Id: "higher", HeightCm: 10, RollRev: 0, PitchRev: 0),
        new(Id: "rolled", HeightCm: 8, RollRev: 0.03, PitchRev: 0),
        new(Id: "pitched", HeightCm: 8, RollRev: 0, PitchRev: -0.03),
        new(Id: "rolled and pitched", HeightCm: 7, RollRev: -0.02, PitchRev: 0.025),
    ];

    [Theory]
    [MemberData(nameof(DataFor_GivenTipsOnAKnownPlane_WhenOf_ThenGivesItsLeanBack))]
    public void GivenTipsOnAKnownPlane_WhenOf_ThenGivesItsLeanBack(TestInput input)
    {
        // Given
        var lean = new Transform(
            new Xyz(Length.Zero, Length.Zero, Length.FromCentimeters(input.HeightCm)),
            Q.FromRpy(new Rpy(Angle.FromRevolutions(input.RollRev), Angle.FromRevolutions(input.PitchRev), Angle.Zero)));
        var tips = MaydayLegId.AllLegIds
            .Select(l => Stance.GetTipPositionInThoraxFrameFor(l, Motion.StandingStill with { Lean = lean }));

        // When
        var fitted = LeanFit.Of(tips);

        // Then
        Assert.True(
            fitted.IsAlmostEqual(lean, Length.FromMicrometers(10), Angle.FromRevolutions(1e-5)),
            $"Fitted {fitted}, expected {lean}.");
        Assert.Equal(0.0, fitted.Xyz.X.Meters);
        Assert.Equal(0.0, fitted.Xyz.Y.Meters);
    }
}
