using JetBrains.Annotations;
using Mayday.Domain;
using RobotDomain.Geometry;
using Xunit;

namespace MaydayTests.Unit.Domain;

/// <summary>
/// What <see cref="LegPostureByPositionMapDictImpl"/> prints: a lookup that falls back to the current posture prints
/// a miss, which the posture it returns does not show when the missing cell has no weight.
/// </summary>
[TestSubject(typeof(LegPostureByPositionMapDictImpl))]
[Collection(nameof(ConsoleCollection))]
public class LegPostureByPositionMapDictImplConsoleTests
{
    [Fact]
    public void GivenMapOfOneCell_WhenGetForItsCentre_ThenPrintsNoMiss()
    {
        // Given
        // On a cell's centre all 26 neighbours are equally near; none of them is mapped here.
        var map = new LegPostureByPositionMapDictImpl(
            new Dictionary<Xyz, List<MaydayLegPosture>> { [Xyz.Zero] = [MaydayLegPosture.Neutral] });
        var console = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);

        // When
        try
        {
            map.GetFor(Xyz.Zero, MaydayLegPosture.Standing);
        }
        finally
        {
            Console.SetOut(console);
        }

        // Then
        Assert.DoesNotContain("No leg posture", output.ToString());
    }

    [Fact]
    public void GivenMapOfOneCell_WhenGetForAnUnmappedCell_ThenPrintsAMiss()
    {
        // Given
        var map = new LegPostureByPositionMapDictImpl(
            new Dictionary<Xyz, List<MaydayLegPosture>> { [Xyz.Zero] = [MaydayLegPosture.Neutral] });
        var console = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);

        // When
        try
        {
            map.GetFor(new Xyz(1, 1, 1), MaydayLegPosture.Standing);
        }
        finally
        {
            Console.SetOut(console);
        }

        // Then
        Assert.Contains("No leg posture", output.ToString());
    }
}
